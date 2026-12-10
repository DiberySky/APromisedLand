namespace TreeGraph.Blazor.Shared.MediaCapture;

/// <summary>本地待上传媒体项。</summary>
public sealed class PendingMediaUploadItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string LocalPath { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string ContentType { get; init; } = "application/octet-stream";
    public long Size { get; init; }
    public string MediaSource { get; init; } = MediaSourceNames.Photo;
    public string? HostType { get; init; }
    public string? HostId { get; init; }
    public string? Usage { get; init; }
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
    public int? DurationSeconds { get; init; }
    public int FailureCount { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// 本地待上传媒体管理。MAUI 提供实现；Web/测试环境可不注册。
/// </summary>
public interface IPendingMediaUploadService
{
    Task<IReadOnlyList<PendingMediaUploadItem>> GetPendingAsync(CancellationToken ct = default);

    Task<PendingMediaUploadItem> SaveAsync(
        CapturedMedia media,
        MediaCaptureOptions options,
        CancellationToken ct = default);

    Task<bool> RemoveAsync(string id, bool deleteFile = true, CancellationToken ct = default);

    Task<UploadedFileMeta?> UploadOneAsync(string id, CancellationToken ct = default);

    Task<IReadOnlyList<UploadedFileMeta>> UploadAllAsync(CancellationToken ct = default);
}
