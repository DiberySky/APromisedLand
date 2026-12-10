namespace TreeGraph.Blazor.Shared.MediaCapture;

/// <summary>媒体来源常量。</summary>
public static class MediaSourceNames
{
    public const string Photo = "photo";
    public const string Video = "video";
    public const string File = "file";
}

/// <summary>文件归属宿主上下文。</summary>
public sealed class MediaHostContext
{
    public string HostType { get; init; } = string.Empty;
    public string HostId { get; init; } = string.Empty;
    public string? Usage { get; init; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(HostType) && !string.IsNullOrWhiteSpace(HostId);
}

/// <summary>采集选项。</summary>
public sealed class MediaCaptureOptions
{
    public MediaHostContext? HostContext { get; init; }
    public string? Usage { get; init; }

    /// <summary>
    /// true：拍摄后进入本地待上传队列，由用户后续补传；
    /// false：拍摄后立即上传。
    /// </summary>
    public bool QueueForLater { get; init; }
}

/// <summary>采集得到的媒体文件。</summary>
public sealed class CapturedMedia
{
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required long Size { get; init; }
    public required Func<Stream> OpenReadStream { get; init; }
    public string? LocalPath { get; init; }
    public string MediaSource { get; init; } = MediaSourceNames.Photo;
    public int? DurationSeconds { get; init; }
    public DateTimeOffset CapturedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>上传完成后统一回传给业务方的文件元数据。</summary>
public sealed record UploadedFileMeta(
    string DocId,
    string FileName,
    string ContentType,
    long Size,
    string? Sha256,
    int Version,
    string Status,
    string? HostType = null,
    string? HostId = null,
    string? Usage = null,
    string? MediaSource = null);
