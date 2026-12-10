using System.Text.Json;
using TreeGraph.Blazor.Shared.MediaCapture;

namespace TreeGraph.Blazor.Maui.MediaCapture;

/// <summary>
/// 本地待上传媒体持久化：JSON 清单 + 应用数据目录中的媒体副本。
/// </summary>
public sealed class PendingMediaUploadStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _rootDir;
    private readonly string _mediaDir;
    private readonly string _manifestPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PendingMediaUploadStore()
    {
        _rootDir = FileSystem.AppDataDirectory;
        _mediaDir = Path.Combine(_rootDir, "pending-media-uploads");
        _manifestPath = Path.Combine(_rootDir, "pending-media-uploads.json");
        Directory.CreateDirectory(_mediaDir);
    }

    public async Task<IReadOnlyList<PendingMediaUploadItem>> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (!File.Exists(_manifestPath)) return Array.Empty<PendingMediaUploadItem>();
            var json = await File.ReadAllTextAsync(_manifestPath, ct);
            return JsonSerializer.Deserialize<List<PendingMediaUploadItem>>(json, JsonOptions)
                ?? new List<PendingMediaUploadItem>();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PendingMediaUploadItem> SaveAsync(
        CapturedMedia media, MediaCaptureOptions options, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var item = await CreateItemAsync(media, options, ct);
            var items = await ReadInternalAsync(ct);
            items.Add(item);
            await WriteInternalAsync(items, ct);
            return item;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(string id, bool deleteFile = true, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await ReadInternalAsync(ct);
            var item = items.FirstOrDefault(x => x.Id == id);
            if (item is null) return false;

            items.Remove(item);
            await WriteInternalAsync(items, ct);

            if (deleteFile && File.Exists(item.LocalPath))
            {
                try { File.Delete(item.LocalPath); } catch { /* 清单删除优先于临时文件清理 */ }
            }
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateFailureAsync(string id, string error, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var items = await ReadInternalAsync(ct);
            var item = items.FirstOrDefault(x => x.Id == id);
            if (item is null) return;

            item.FailureCount++;
            item.LastError = error;
            await WriteInternalAsync(items, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<PendingMediaUploadItem> CreateItemAsync(
        CapturedMedia media, MediaCaptureOptions options, CancellationToken ct)
    {
        var extension = Path.GetExtension(media.FileName);
        if (string.IsNullOrWhiteSpace(extension))
            extension = media.MediaSource == MediaSourceNames.Video ? ".mp4" : ".jpg";

        var localPath = Path.Combine(_mediaDir, $"{Guid.NewGuid():N}{extension}");
        await using (var source = media.OpenReadStream())
        await using (var target = File.Create(localPath))
        {
            await source.CopyToAsync(target, ct);
        }

        var size = new FileInfo(localPath).Length;
        return new PendingMediaUploadItem
        {
            LocalPath = localPath,
            FileName = media.FileName,
            ContentType = media.ContentType,
            Size = size,
            MediaSource = media.MediaSource,
            HostType = options.HostContext?.HostType,
            HostId = options.HostContext?.HostId,
            Usage = options.HostContext?.Usage ?? options.Usage,
            CapturedAt = media.CapturedAt,
            DurationSeconds = media.DurationSeconds,
        };
    }

    private async Task<List<PendingMediaUploadItem>> ReadInternalAsync(CancellationToken ct)
    {
        if (!File.Exists(_manifestPath)) return new List<PendingMediaUploadItem>();
        var json = await File.ReadAllTextAsync(_manifestPath, ct);
        return JsonSerializer.Deserialize<List<PendingMediaUploadItem>>(json, JsonOptions)
            ?? new List<PendingMediaUploadItem>();
    }

    private async Task WriteInternalAsync(List<PendingMediaUploadItem> items, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        await File.WriteAllTextAsync(_manifestPath, json, ct);
    }
}
