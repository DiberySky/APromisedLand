using System.Collections.Concurrent;
using System.Diagnostics;                    // ★ 新增
using System.Security.Cryptography;
using System.Text;
using TreeGraph.FileStorageApi.Data;
using TreeGraph.FileStorageApi.Entities;
using TreeGraph.FileStorageApi.Security;
using TreeGraph.FileStorageApi.Storage;
using TreeGraph.Shared.FileStorageSky.Contracts;   // ★ DTO 已迁移到 Shared
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace TreeGraph.FileStorageApi.Uploads;

public sealed class FileUploadService : IFileUploadService
{
    private const int DefaultChunkSize = 4 * 1024 * 1024;
    private const int MinChunkSize     = 256 * 1024;
    private const int MaxChunkSize     = 16 * 1024 * 1024;
    private const long MaxTotalSize    = 2L * 1024 * 1024 * 1024;
    private const int MaxVersionRetries = 5;
    private static readonly TimeSpan SessionTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan MergeTimeout = TimeSpan.FromMinutes(10);
    private const int ChunkDeleteBatchSize = 20;

    private readonly FileStorageContext _db;
    private readonly IObjectStorage _storage;
    private readonly ICallerContext _caller;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<UploadCleanupOptions> _cleanupOptions;
    private readonly ILogger<FileUploadService> _logger;

    public FileUploadService(
        FileStorageContext db,
        IObjectStorage storage,
        ICallerContext caller,
        IServiceScopeFactory scopeFactory,
        IOptions<UploadCleanupOptions> cleanupOptions,
        ILogger<FileUploadService> logger)
    {
        _db             = db;
        _storage        = storage;
        _caller         = caller;
        _scopeFactory   = scopeFactory;
        _cleanupOptions = cleanupOptions;
        _logger         = logger;
    }

    // ───────────────────────────────────────────────────────────
    // 1. 初始化 / 恢复会话
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task<InitiateUploadResponse> InitiateAsync(
        InitiateUploadRequest request, CancellationToken ct)
    {
        if (request.TotalSize <= 0 || request.TotalSize > MaxTotalSize)
            throw new UploadValidationException(
                $"文件大小必须在 1 字节至 {MaxTotalSize} 字节之间。");

        if (!string.IsNullOrWhiteSpace(request.Fingerprint))
        {
            // 在 LINQ 外求值 Tenant：避免 EF 的 ExpressionTreeFuncletizer
            // 把 InvalidTenantException 包装成 InvalidOperationException，
            // 绕过 Program.cs 的全局中间件（→400），最终被吞成 500。
            var tenant = _caller.Tenant;
            var existing = await _db.UploadSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.Tenant == tenant &&
                    s.Fingerprint == request.Fingerprint &&
                    (s.Status == "pending" ||
                     s.Status == "uploading" ||
                     s.Status == "merging") &&
                    s.ExpiresAt > DateTimeOffset.UtcNow, ct);

            if (existing is not null)
            {
                if (existing.TotalSize != request.TotalSize)
                    throw new UploadValidationException(
                        $"Fingerprint 命中的既有会话文件大小（{existing.TotalSize}）" +
                        $"与本次请求（{request.TotalSize}）不一致。");

                _logger.LogInformation(
                    "Fingerprint 命中活跃会话 {UploadId}（状态 {Status}），复用。",
                    existing.Id, existing.Status);

                return UploadResponseFactory.FromSession(existing, resumed: true);
            }
        }

        var chunkSize = NormalizeChunkSize(request.ChunkSize, request.TotalSize);
        var totalChunks = (int)Math.Ceiling((double)request.TotalSize / chunkSize);

        var session = new UploadSessionEntity
        {
            Tenant      = _caller.Tenant,
            FileName    = request.FileName,
            ContentType = request.ContentType,
            TotalSize   = request.TotalSize,
            ChunkSize   = chunkSize,
            TotalChunks = totalChunks,
            Status      = "pending",
            DocId       = request.DocId,
            Fingerprint = string.IsNullOrWhiteSpace(request.Fingerprint)
                            ? null : request.Fingerprint,
            CreatedAt   = DateTimeOffset.UtcNow,
            UpdatedAt   = DateTimeOffset.UtcNow,
            ExpiresAt   = DateTimeOffset.UtcNow.Add(SessionTtl),
        };

        _db.UploadSessions.Add(session);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            _db.Entry(session).State = EntityState.Detached;
            var tenant = _caller.Tenant;
            var existing = await _db.UploadSessions
                .AsNoTracking()
                .FirstAsync(s => s.Tenant == tenant &&
                                 s.Fingerprint == session.Fingerprint &&
                                 (s.Status == "pending" ||
                                  s.Status == "uploading" ||
                                  s.Status == "merging"), ct);
            return UploadResponseFactory.FromSession(existing, resumed: true);
        }

        return UploadResponseFactory.FromSession(session, resumed: false);
    }

    // ───────────────────────────────────────────────────────────
    // 2. 上传分块
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task<UploadChunkResponse> UploadChunkAsync(
        Guid uploadId, int chunkIndex, Stream data, long contentLength,
        string? expectedSha256, CancellationToken ct)
    {
        var session = await GetActiveSessionAsync(uploadId, ct);

        if (chunkIndex < 0 || chunkIndex >= session.TotalChunks)
            throw new UploadValidationException(
                $"分块索引必须在 [0, {session.TotalChunks}) 范围内。");

        if (contentLength <= 0 || contentLength > session.ChunkSize)
            throw new UploadValidationException(
                $"分块大小必须在 1 至 {session.ChunkSize} 字节之间。");

        var buffer = new byte[contentLength];
        var read = 0;
        while (read < contentLength)
        {
            var n = await data.ReadAsync(
                buffer.AsMemory(read, (int)contentLength - read), ct);
            if (n == 0) break;
            read += n;
        }
        if (read != contentLength)
            throw new UploadValidationException(
                $"分块读取不完整：期望 {contentLength}，实际 {read}。");

        var computed = Convert.ToHexString(SHA256.HashData(buffer));

        if (!string.IsNullOrWhiteSpace(expectedSha256) &&
            !string.Equals(computed, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new UploadValidationException(
                $"分块 {chunkIndex} SHA256 不匹配：期望 {expectedSha256}，实际 {computed}。");
        }

        await _db.UpsertChunkAsync(uploadId, chunkIndex, buffer, computed, ct);

        await _db.UploadSessions
            .Where(s => s.Id == uploadId && s.Status == "pending")
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "uploading")
                .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

        var receivedCount = await _db.UploadChunks
            .CountAsync(c => c.UploadId == uploadId, ct);

        return new UploadChunkResponse(
            uploadId, chunkIndex, receivedCount, session.TotalChunks);
    }

    // ───────────────────────────────────────────────────────────
    // 3. 查询状态
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task<UploadStatusResponse> GetStatusAsync(
        Guid uploadId, CancellationToken ct)
    {
        var session = await _db.UploadSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == uploadId, ct)
            ?? throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Tenant != _caller.Tenant)
            throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        var received = await _db.UploadChunks
            .Where(c => c.UploadId == uploadId)
            .Select(c => c.ChunkIndex)
            .OrderBy(i => i)
            .ToListAsync(ct);

        return UploadResponseFactory.FromSession(session, received);
    }

    // ───────────────────────────────────────────────────────────
    // 4. 完成（支持 failed 重试）★ 最关键
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task<CompleteUploadResponse> CompleteAsync(
        Guid uploadId, CompleteUploadRequest request, CancellationToken ct)
    {
        var pre = await _db.UploadSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == uploadId, ct)
            ?? throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (pre.Tenant != _caller.Tenant)
            throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (pre.Status == "completed")
        {
            return new CompleteUploadResponse(
                pre.Id, pre.DocId!, pre.Version ?? 1, pre.ObjectKey!,
                pre.TotalSize, pre.Sha256);
        }
        if (pre.Status == "merging")
            throw new UploadConflictException("上传正在合并中，请稍后查询状态。");
        if (pre.Status == "expired")
            throw new UploadGoneException("上传会话已过期。");
        if (pre.ExpiresAt < DateTimeOffset.UtcNow)
            throw new UploadGoneException("上传会话已过期。");

        var allowedFromStates = new List<string> { "pending", "uploading" };
        if (pre.Status == "failed")
        {
            var present = await _db.UploadChunks
                .CountAsync(c => c.UploadId == uploadId, ct);
            if (present != pre.TotalChunks)
                throw new UploadConflictException(
                    $"会话状态为 'failed' 且分块不完整（{present}/{pre.TotalChunks}），" +
                    $"请用相同 Fingerprint 重新 initiate。");
            allowedFromStates.Add("failed");
        }

        var claimed = await _db.UploadSessions
            .Where(s => s.Id == uploadId && allowedFromStates.Contains(s.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "merging")
                .SetProperty(x => x.ErrorMessage, (string?)null)
                .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

        if (claimed == 0)
            throw new UploadConflictException("上传状态已变更，请查询最新状态后重试。");

        var session = await _db.UploadSessions
            .FirstAsync(s => s.Id == uploadId, ct);

        var chunkIndexes = await _db.UploadChunks
            .Where(c => c.UploadId == uploadId)
            .Select(c => c.ChunkIndex)
            .OrderBy(i => i)
            .ToListAsync(ct);

        if (chunkIndexes.Count != session.TotalChunks)
        {
            var missing = Enumerable.Range(0, session.TotalChunks)
                .Except(chunkIndexes).Take(20).ToList();
            await MarkFailedAsync(uploadId,
                $"分块不完整：已收 {chunkIndexes.Count}/{session.TotalChunks}，缺失：{string.Join(",", missing)}");
            throw new UploadValidationException(
                $"分块不完整：已收 {chunkIndexes.Count}/{session.TotalChunks}");
        }

        var docId = request.DocId ?? session.DocId ?? Guid.NewGuid().ToString("N");

        DocumentMetadataEntity metadata = null!;
        string objectKey = string.Empty;
        int version = 0;

        for (int attempt = 0; ; attempt++)
        {
            version = await NextVersionAsync(session.Tenant, docId, ct);
            objectKey = BuildObjectKey(session.Tenant, docId, version, session.FileName);

            metadata = new DocumentMetadataEntity
            {
                Tenant       = session.Tenant,
                DocId        = docId,
                Version      = version,
                FileName     = session.FileName,
                ContentType  = session.ContentType,
                Size         = session.TotalSize,
                ObjectKey    = objectKey,
                Status       = "pending_upload",
                TagsJson     = request.TagsJson,
                MetadataJson = request.MetadataJson,
                HostType     = string.IsNullOrWhiteSpace(request.HostType) ? null : request.HostType,
                HostId       = string.IsNullOrWhiteSpace(request.HostId) ? null : request.HostId,
                Usage        = string.IsNullOrWhiteSpace(request.Usage) ? null : request.Usage,
                MediaSource  = string.IsNullOrWhiteSpace(request.MediaSource) ? null : request.MediaSource,
                CreatedAt    = DateTimeOffset.UtcNow,
                UpdatedAt    = DateTimeOffset.UtcNow,
            };
            _db.DocumentMetadata.Add(metadata);

            try { await _db.SaveChangesAsync(ct); break; }
            catch (DbUpdateException ex) when (
                IsUniqueViolation(ex) && attempt < MaxVersionRetries - 1)
            {
                _db.Entry(metadata).State = EntityState.Detached;
                _logger.LogWarning(
                    "版本冲突（docId={DocId}, version={Version}），第 {Attempt} 次重试",
                    docId, version, attempt + 1);
                await Task.Delay(TimeSpan.FromMilliseconds(50 * (attempt + 1)), ct);
            }
        }

        using var mergeCts = new CancellationTokenSource(MergeTimeout);
        var mergeCt = mergeCts.Token;

        try
        {
            var uploadIdLocal = uploadId;
            var totalChunks = session.TotalChunks;

            await using var chunked = new ChunkedReadStream(
                session.TotalSize, totalChunks,
                async (index, innerCt) =>
                {
                    var chunk = await _db.UploadChunks
                        .AsNoTracking()
                        .Where(c => c.UploadId == uploadIdLocal && c.ChunkIndex == index)
                        .Select(c => c.Data)
                        .FirstOrDefaultAsync(innerCt);
                    return chunk;
                });

            await using var hashing = new HashingReadStream(chunked);

            await _storage.PutAsync(
                objectKey, hashing, session.TotalSize, session.ContentType, mergeCt);

            if (hashing.Hash is null)
            {
                var drain = new byte[8192];
                while (await hashing.ReadAsync(drain, mergeCt) > 0) { }
            }

            var computed = hashing.Hash
                ?? throw new UploadValidationException("未能计算 SHA256（流未读到 EOF）。");

            if (!string.IsNullOrWhiteSpace(request.Sha256) &&
                !string.Equals(computed, request.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                try { await _storage.DeleteAsync(objectKey, CancellationToken.None); }
                catch (Exception ex) { _logger.LogWarning(ex, "回删校验失败对象：{Key}", objectKey); }

                await MarkFailedAsync(uploadId,
                    $"SHA256 校验失败：期望 {request.Sha256}，实际 {computed}。");
                throw new UploadValidationException("SHA256 校验失败。");
            }

            session.Sha256 = request.Sha256 ?? computed;

            await using var tx = await _db.Database.BeginTransactionAsync(mergeCt);

            metadata.Status    = "active";
            metadata.Sha256    = session.Sha256;
            metadata.UpdatedAt = DateTimeOffset.UtcNow;

            _db.DocumentAudits.Add(new DocumentAuditEntity
            {
                DocId       = docId,
                Tenant      = session.Tenant,
                Action      = "completed_upload",
                Actor       = _caller.Actor,
                DetailsJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    uploadId  = session.Id,
                    size      = session.TotalSize,
                    sha256    = session.Sha256,
                    objectKey,
                }),
            });

            _db.IndexTasks.Add(new IndexTaskEntity
            {
                DocId  = docId,
                Tenant = session.Tenant,
                Status = "pending",
            });

            session.Status      = "completed";
            session.DocId       = docId;
            session.Version     = version;
            session.ObjectKey   = objectKey;
            session.CompletedAt = DateTimeOffset.UtcNow;
            session.UpdatedAt   = DateTimeOffset.UtcNow;

            await DeleteChunksInBatchesAsync(uploadId, mergeCt);

            await _db.SaveChangesAsync(mergeCt);
            await tx.CommitAsync(mergeCt);

            _logger.LogInformation(
                "上传完成 {UploadId}：docId={DocId}, version={Version}, key={Key}",
                session.Id, docId, version, objectKey);

            return new CompleteUploadResponse(
                session.Id, docId, version, objectKey,
                session.TotalSize, session.Sha256);
        }
        catch (UploadValidationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await MarkFailedAsync(uploadId, ex.Message);
            _logger.LogError(ex, "合并上传失败：{UploadId}", uploadId);
            throw;
        }
    }

    // ───────────────────────────────────────────────────────────
    // 5. 续期
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task RenewAsync(Guid uploadId, CancellationToken ct)
    {
        var session = await _db.UploadSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == uploadId, ct)
            ?? throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Tenant != _caller.Tenant)
            throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Status is "completed" or "failed")
            throw new UploadConflictException(
                $"上传会话状态为 '{session.Status}'，不允许续期。");
        if (session.Status is "expired" || session.ExpiresAt < DateTimeOffset.UtcNow)
            throw new UploadGoneException("上传会话已过期。");

        var newExpiry = DateTimeOffset.UtcNow.Add(SessionTtl);
        var updated = await _db.UploadSessions
            .Where(s => s.Id == uploadId &&
                        (s.Status == "pending" || s.Status == "uploading" || s.Status == "merging"))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ExpiresAt, newExpiry)
                .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

        if (updated == 0)
            throw new UploadConflictException("上传状态已变更，请查询最新状态后重试。");
    }

    // ───────────────────────────────────────────────────────────
    // 6. 取消
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task CancelAsync(Guid uploadId, CancellationToken ct)
    {
        var session = await _db.UploadSessions
            .FirstOrDefaultAsync(s => s.Id == uploadId, ct)
            ?? throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Tenant != _caller.Tenant)
            throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Status is "completed" or "merging")
            throw new UploadConflictException(
                $"上传会话状态为 '{session.Status}'，不允许取消。");

        await DeleteChunksInBatchesAsync(uploadId, ct);

        session.Status = "expired";
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    // ───────────────────────────────────────────────────────────
    // 7. 清理
    // ───────────────────────────────────────────────────────────
    [DebuggerDisableUserUnhandledExceptions]                    // ★
    public async Task<int> CleanupExpiredAsync(CancellationToken ct)
    {
        var opts = _cleanupOptions.Value;
        var now = DateTimeOffset.UtcNow;
        var batchSize = opts.EffectiveBatchSize;
        var removed = 0;

        while (true)
        {
            var batch = await _db.UploadSessions
                .Where(s => s.ExpiresAt < now &&
                            s.Status != "completed" &&
                            s.Status != "merging")
                .OrderBy(s => s.ExpiresAt)
                .Select(s => s.Id)
                .Take(batchSize)
                .ToListAsync(ct);

            if (batch.Count == 0) break;

            foreach (var id in batch)
                await DeleteChunksInBatchesAsync(id, ct);

            await _db.UploadSessions
                .Where(s => batch.Contains(s.Id))
                .ExecuteDeleteAsync(ct);

            removed += batch.Count;
            if (batch.Count < batchSize) break;
        }

        var completedRetention = opts.EffectiveCompletedRetention;
        if (completedRetention > TimeSpan.Zero)
        {
            var completedBefore = now - completedRetention;

            while (true)
            {
                var batch = await _db.UploadSessions
                    .Where(s => s.Status == "completed" &&
                                s.CompletedAt != null &&
                                s.CompletedAt < completedBefore)
                    .OrderBy(s => s.CompletedAt)
                    .Select(s => s.Id)
                    .Take(batchSize)
                    .ToListAsync(ct);

                if (batch.Count == 0) break;

                await _db.UploadSessions
                    .Where(s => batch.Contains(s.Id))
                    .ExecuteDeleteAsync(ct);

                if (batch.Count < batchSize) break;
            }
        }

        var staleMergingBefore = now - opts.EffectiveStaleMerging;
        await _db.UploadSessions
            .Where(s => s.Status == "merging" && s.UpdatedAt < staleMergingBefore)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "failed")
                .SetProperty(x => x.ErrorMessage, "合并超时，已由清理器标记失败")
                .SetProperty(x => x.UpdatedAt, now), ct);

        var stalePendingBefore = now - opts.EffectiveStalePending;

        while (true)
        {
            var orphans = await _db.DocumentMetadata
                .Where(m => m.Status == "pending_upload" &&
                            m.UpdatedAt < stalePendingBefore)
                .OrderBy(m => m.UpdatedAt)
                .Take(batchSize)
                .ToListAsync(ct);

            if (orphans.Count == 0) break;

            var failedKeys = new ConcurrentBag<string>();

            await Parallel.ForEachAsync(
                orphans,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = opts.EffectiveOrphanDeleteConcurrency,
                    CancellationToken = ct,
                },
                async (orphan, innerCt) =>
                {
                    try
                    {
                        await _storage.DeleteAsync(orphan.ObjectKey, innerCt);
                        _logger.LogWarning("清理孤儿对象：{Key}", orphan.ObjectKey);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "清理孤儿对象失败：{Key}", orphan.ObjectKey);
                        failedKeys.Add(orphan.ObjectKey);
                    }
                });

            var failedSet = new HashSet<string>(failedKeys, StringComparer.Ordinal);
            var toDelete = new List<DocumentMetadataEntity>();

            foreach (var orphan in orphans)
            {
                if (failedSet.Contains(orphan.ObjectKey))
                {
                    orphan.UpdatedAt = now;
                }
                else
                {
                    toDelete.Add(orphan);
                }
            }

            if (toDelete.Count > 0)
                _db.DocumentMetadata.RemoveRange(toDelete);

            await _db.SaveChangesAsync(ct);

            if (orphans.Count < batchSize) break;
        }

        while (true)
        {
            var pendings = await _db.DocumentMetadata
                .Where(m => m.Status == "delete_pending" &&
                            m.UpdatedAt < stalePendingBefore)
                .OrderBy(m => m.UpdatedAt)
                .Take(batchSize)
                .ToListAsync(ct);

            if (pendings.Count == 0) break;

            foreach (var p in pendings)
            {
                bool ok = false;
                try { ok = await _storage.DeleteAsync(p.ObjectKey, ct); }
                catch (Exception ex) { _logger.LogWarning(ex, "重试删除失败：{Key}", p.ObjectKey); }

                p.Status = ok ? "deleted" : "delete_pending";
                p.UpdatedAt = now;
            }
            await _db.SaveChangesAsync(ct);

            if (pendings.Count < batchSize) break;
        }

        while (true)
        {
            var failedIds = await _db.UploadSessions
                .Where(s => s.Status == "failed" && s.UpdatedAt < stalePendingBefore)
                .OrderBy(s => s.UpdatedAt)
                .Select(s => s.Id)
                .Take(batchSize)
                .ToListAsync(ct);

            if (failedIds.Count == 0) break;

            foreach (var id in failedIds)
                await DeleteChunksInBatchesAsync(id, ct);

            await _db.UploadSessions
                .Where(s => failedIds.Contains(s.Id))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, "cleaned")
                    .SetProperty(x => x.UpdatedAt, now), ct);

            if (failedIds.Count < batchSize) break;
        }

        return removed;
    }

    // ───────────────────────────────────────────────────────────
    // 私有辅助（同样加属性，覆盖所有 throw 路径）
    // ───────────────────────────────────────────────────────────

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    private async Task DeleteChunksInBatchesAsync(
        Guid uploadId, CancellationToken ct)
    {
        const string sql = """
            DELETE FROM "UploadChunks"
            WHERE "Id" IN (
                SELECT "Id" FROM "UploadChunks"
                WHERE "UploadId" = @uploadId
                LIMIT @batch
            )
            """;

        while (true)
        {
            var deleted = await _db.Database.ExecuteSqlRawAsync(
                sql,
                new object[]
                {
                    new NpgsqlParameter("uploadId", uploadId),
                    new NpgsqlParameter("batch", ChunkDeleteBatchSize),
                },
                ct);

            if (deleted == 0) break;
        }
    }

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    private async Task<UploadSessionEntity> GetActiveSessionAsync(
        Guid uploadId, CancellationToken ct)
    {
        var session = await _db.UploadSessions
            .FirstOrDefaultAsync(s => s.Id == uploadId, ct)
            ?? throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Tenant != _caller.Tenant)
            throw new UploadNotFoundException($"上传会话不存在：{uploadId}");

        if (session.Status is "completed" or "failed" or "merging")
            throw new UploadConflictException(
                $"上传会话状态为 '{session.Status}'，不允许继续操作。");

        if (session.Status == "expired")
            throw new UploadGoneException("上传会话已过期。");

        if (session.ExpiresAt < DateTimeOffset.UtcNow)
        {
            await _db.UploadSessions
                .Where(s => s.Id == uploadId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "expired"), ct);
            throw new UploadGoneException("上传会话已过期。");
        }

        return session;
    }

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    private async Task MarkFailedAsync(Guid uploadId, string reason)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FileStorageContext>();

            await db.UploadSessions
                .Where(s => s.Id == uploadId &&
                            (s.Status == "merging" || s.Status == "uploading"))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, "failed")
                    .SetProperty(x => x.ErrorMessage,
                        reason.Length > 2000 ? reason[..2000] : reason)
                    .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow),
                    CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "标记上传失败时出错：{UploadId}", uploadId);
        }
    }

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    private async Task<int> NextVersionAsync(
        string tenant, string docId, CancellationToken ct)
    {
        var maxVersion = await _db.DocumentMetadata
            .Where(d => d.Tenant == tenant && d.DocId == docId)
            .MaxAsync(d => (int?)d.Version, ct);

        return (maxVersion ?? 0) + 1;
    }

    // ─── 纯静态方法无需属性 ───

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is Npgsql.PostgresException pg && pg.SqlState == "23505";

    private static string SanitizeSegment(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "unknown";
        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
            sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
        var s = sb.ToString().Trim('.');
        return string.IsNullOrEmpty(s) ? "unknown" : s;
    }

    private static string BuildObjectKey(
        string tenant, string docId, int version, string fileName)
    {
        var safeTenant = SanitizeSegment(tenant);
        var safeDocId  = SanitizeSegment(docId);
        var safeName   = SanitizeSegment(fileName);
        return $"{safeTenant}/{safeDocId}/v{version}/{safeName}";
    }

    private static int NormalizeChunkSize(int? requested, long totalSize)
    {
        var chunkSize = Math.Clamp(requested ?? DefaultChunkSize, MinChunkSize, MaxChunkSize);

        const int maxChunks = 10000;
        if (totalSize / chunkSize > maxChunks)
            chunkSize = (int)Math.Ceiling((double)totalSize / maxChunks);

        return Math.Max(chunkSize, MinChunkSize);
    }
}