using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Api.MessagingSky;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Api.NodeEavSky.Services;

/// <summary>
/// 文件 / 定位实体的绑定数据读写（binding_payload）。
///
/// 与 EAV 属性值分离：一个绑定只有一份 payload（entity_id 主键）。
/// 文件实体对应 payload 中的 <c>files</c> 数组（一个绑定可挂多个文件）；
/// 文件对象删除采用「DB 提交后级联」策略，失败由孤儿清理兜底。
/// </summary>
public class BindingPayloadService
{
    private readonly TreeGraphDbContext _db;
    private readonly IFileStorageDeleter _fileDeleter;
    private readonly TreeGraphRequestTransaction _requestTransaction;
    private readonly ILogger<BindingPayloadService> _logger;

    public BindingPayloadService(
        TreeGraphDbContext db,
        IFileStorageDeleter fileDeleter,
        TreeGraphRequestTransaction requestTransaction,
        ILogger<BindingPayloadService> logger)
    {
        _db = db;
        _fileDeleter = fileDeleter;
        _requestTransaction = requestTransaction;
        _logger = logger;
    }

    public async Task<BindingPayload?> GetAsync(
        string entityId, CancellationToken ct = default)
        => await _db.BindingPayloads
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.EntityId == entityId, ct);

    /// <summary>
    /// 写入 payload。replaceAll=false 时与现有 JSON 合并（PATCH 语义）。
    /// expectedUpdatedAt 非空时做乐观锁校验。
    /// </summary>
    public async Task SaveAsync(
        string entityId,
        Dictionary<string, JsonElement> values,
        bool replaceAll,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken ct = default)
    {
        var row = await _db.BindingPayloads
            .FirstOrDefaultAsync(x => x.EntityId == entityId, ct);

        if (expectedUpdatedAt is { } expected && row is not null
            && row.UpdatedAt.UtcDateTime != expected.UtcDateTime)
        {
            throw new EavConcurrencyException(expected, row.UpdatedAt);
        }

        var oldFiles = row is null ? [] : ExtractFileRefs(row.PayloadJson);
        var newJson = replaceAll || row is null
            ? Serialize(values)
            : Merge(row.PayloadJson, values);

        var now = DateTimeOffset.UtcNow;
        if (row is null)
        {
            row = new BindingPayload
            {
                EntityId = entityId,
                PayloadJson = newJson,
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.BindingPayloads.Add(row);
        }
        else
        {
            row.PayloadJson = newJson;
            row.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(ct);

        // 新列表中不再出现的文件（docId + version 均需匹配）→ 提交后级联删除
        var newFiles = ExtractFileRefs(newJson);
        var removed = oldFiles
            .Where(oldRef => !newFiles.Any(n =>
                n.DocId == oldRef.DocId && n.Version == oldRef.Version))
            .ToList();
        if (removed.Count > 0)
            await ScheduleFileDeleteAsync(entityId, removed, ct);
    }

    public async Task DeleteAsync(string entityId, CancellationToken ct = default)
    {
        var row = await _db.BindingPayloads
            .FirstOrDefaultAsync(x => x.EntityId == entityId, ct);
        if (row is null) return;

        var fileRefs = ExtractFileRefs(row.PayloadJson);
        _db.BindingPayloads.Remove(row);
        await _db.SaveChangesAsync(ct);

        if (fileRefs.Count > 0)
            await ScheduleFileDeleteAsync(entityId, fileRefs, ct);
    }

    private async Task ScheduleFileDeleteAsync(
        string entityId, IReadOnlyList<(string DocId, int? Version)> fileRefs,
        CancellationToken ct)
    {
        await _requestTransaction.AfterCommitAsync(async cleanupCt =>
        {
            try
            {
                await _fileDeleter.DeleteBatchAsync(fileRefs, cleanupCt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "绑定 payload 文件级联删除失败（{Count} 个），将留后台补偿：entityId={EntityId}",
                    fileRefs.Count, entityId);
            }
        }, ct);
    }

    private static string Serialize(Dictionary<string, JsonElement> values)
        => JsonSerializer.Serialize(values);

    private static string Merge(
        string existingJson, Dictionary<string, JsonElement> values)
    {
        Dictionary<string, JsonElement> merged;
        try
        {
            merged = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(existingJson)
                     ?? new Dictionary<string, JsonElement>();
        }
        catch
        {
            merged = new Dictionary<string, JsonElement>();
        }

        foreach (var (key, value) in values)
            merged[key] = value;

        return JsonSerializer.Serialize(merged);
    }

    /// <summary>从 payload 的 files[].docId / version 提取全部文件引用。</summary>
    private static List<(string DocId, int? Version)> ExtractFileRefs(string json)
    {
        var refs = new List<(string DocId, int? Version)>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("files", out var files)
                || files.ValueKind != JsonValueKind.Array)
                return refs;

            foreach (var file in files.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object) continue;
                if (!file.TryGetProperty("docId", out var docIdEl)
                    || docIdEl.ValueKind != JsonValueKind.String)
                    continue;

                var docId = docIdEl.GetString();
                if (string.IsNullOrWhiteSpace(docId)) continue;

                int? version = file.TryGetProperty("version", out var verEl)
                    && verEl.ValueKind == JsonValueKind.Number
                    && verEl.TryGetInt32(out var v)
                        ? v : null;
                refs.Add((docId, version));
            }
        }
        catch
        {
            // 损坏的 JSON：按无文件引用处理
        }
        return refs;
    }
}