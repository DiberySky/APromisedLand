using System.Text.Json;
using TreeGraph.Blazor.Shared.Common;
using TreeGraph.Blazor.Shared.FileStorageSky.Services;
using TreeGraph.Blazor.Shared.MediaCapture;
using TreeGraph.Shared.FileStorageSky.Contracts;

namespace TreeGraph.Blazor.Maui.MediaCapture;

/// <summary>
/// 本地待上传媒体服务：保存拍摄结果，并在后续补传到文件服务。
/// </summary>
public sealed class PendingMediaUploadService : IPendingMediaUploadService
{
    private readonly PendingMediaUploadStore _store;
    private readonly IFileStorageClient _fileStorage;

    public PendingMediaUploadService(PendingMediaUploadStore store, IFileStorageClient fileStorage)
    {
        _store = store;
        _fileStorage = fileStorage;
    }

    public Task<IReadOnlyList<PendingMediaUploadItem>> GetPendingAsync(CancellationToken ct = default)
        => _store.LoadAsync(ct);

    public Task<PendingMediaUploadItem> SaveAsync(
        CapturedMedia media, MediaCaptureOptions options, CancellationToken ct = default)
        => _store.SaveAsync(media, options, ct);

    public Task<bool> RemoveAsync(string id, bool deleteFile = true, CancellationToken ct = default)
        => _store.RemoveAsync(id, deleteFile, ct);

    public async Task<UploadedFileMeta?> UploadOneAsync(string id, CancellationToken ct = default)
    {
        var items = await _store.LoadAsync(ct);
        var item = items.FirstOrDefault(x => x.Id == id);
        if (item is null) return null;

        try
        {
            var source = new StreamUploadSource(
                item.FileName, item.ContentType, item.Size,
                () => File.OpenRead(item.LocalPath));
            var meta = await UploadSourceAsync(source, item, ct);
            await _store.RemoveAsync(item.Id, true, ct);
            return meta;
        }
        catch (Exception ex)
        {
            await _store.UpdateFailureAsync(item.Id, ex.Message, ct);
            throw;
        }
    }

    public async Task<IReadOnlyList<UploadedFileMeta>> UploadAllAsync(CancellationToken ct = default)
    {
        var results = new List<UploadedFileMeta>();
        var items = await _store.LoadAsync(ct);
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var meta = await UploadOneAsync(item.Id, ct);
                if (meta is not null) results.Add(meta);
            }
            catch
            {
                // 单条失败已记录到清单；继续尝试后续项。
            }
        }
        return results;
    }

    private async Task<UploadedFileMeta> UploadSourceAsync(
        IUploadSource source, PendingMediaUploadItem item, CancellationToken ct)
    {
        var fingerprint = $"{source.FileName}:{source.Size}";
        var chunkSize = source.Size >= 256L * 1024
            ? (int)Math.Min(8L * 1024 * 1024, source.Size)
            : (int?)null;

        var init = await _fileStorage.InitiateUploadAsync(new InitiateUploadRequest
        {
            FileName = source.FileName,
            ContentType = source.ContentType,
            TotalSize = source.Size,
            ChunkSize = chunkSize,
            Fingerprint = fingerprint,
        }, ct);

        var uploadedChunks = 0;
        if (init.Resumed)
        {
            var status = await _fileStorage.GetUploadStatusAsync(init.UploadId, ct);
            uploadedChunks = status.ReceivedCount;
        }
        var uploadedBytes = (long)uploadedChunks * init.ChunkSize;

        await using var stream = source.OpenReadStream();
        if (uploadedBytes > 0)
        {
            var drain = new byte[Math.Min(81920, uploadedBytes)];
            var remaining = uploadedBytes;
            while (remaining > 0)
            {
                var n = await stream.ReadAsync(drain.AsMemory(0, (int)Math.Min(drain.Length, remaining)), ct);
                if (n == 0) throw new InvalidOperationException("待上传文件流意外结束。");
                remaining -= n;
            }
        }

        var buffer = new byte[init.ChunkSize];
        for (var i = uploadedChunks; i < init.TotalChunks; i++)
        {
            ct.ThrowIfCancellationRequested();
            var read = 0;
            while (read < init.ChunkSize)
            {
                var n = await stream.ReadAsync(buffer.AsMemory(read, init.ChunkSize - read), ct);
                if (n == 0) break;
                read += n;
            }
            if (read == 0) break;

            using var ms = new MemoryStream(buffer, 0, read);
            await _fileStorage.UploadChunkAsync(init.UploadId, i, ms, read, expectedSha256: null, ct);
        }

        var metadata = new Dictionary<string, object?>
        {
            ["capturedAt"] = item.CapturedAt,
            ["durationSeconds"] = item.DurationSeconds,
            ["pendingUploadId"] = item.Id,
        };
        var complete = await _fileStorage.CompleteUploadAsync(init.UploadId, new CompleteUploadRequest
        {
            MetadataJson = JsonSerializer.Serialize(metadata),
            HostType = item.HostType,
            HostId = item.HostId,
            Usage = item.Usage,
            MediaSource = item.MediaSource,
        }, ct);

        var full = await _fileStorage.GetFileByDocIdAsync(complete.DocId, complete.Version, ct);
        return full is not null
            ? new UploadedFileMeta(
                full.DocId, full.FileName, full.ContentType, full.Size,
                full.Sha256, full.Version, full.Status,
                full.HostType, full.HostId, full.Usage, full.MediaSource)
            : new UploadedFileMeta(
                complete.DocId, source.FileName, source.ContentType, complete.Size,
                complete.Sha256, complete.Version, "active",
                item.HostType, item.HostId, item.Usage, item.MediaSource);
    }
}
