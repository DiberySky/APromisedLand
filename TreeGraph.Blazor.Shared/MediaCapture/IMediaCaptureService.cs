namespace TreeGraph.Blazor.Shared.MediaCapture;

/// <summary>
/// 平台媒体采集能力。Shared 层不直接依赖 MAUI FileResult。
/// </summary>
public interface IMediaCaptureService
{
    /// <summary>是否支持调用相机拍照。</summary>
    bool IsPhotoSupported { get; }

    /// <summary>是否支持调用相机录像。</summary>
    bool IsVideoSupported { get; }

    /// <summary>是否支持从本机相册选择照片。</summary>
    bool IsPhotoPickSupported { get; }

    /// <summary>是否支持从本机相册选择视频。</summary>
    bool IsVideoPickSupported { get; }

    Task<CapturedMedia?> CapturePhotoAsync(
        MediaCaptureOptions options,
        CancellationToken ct = default);

    Task<CapturedMedia?> CaptureVideoAsync(
        MediaCaptureOptions options,
        CancellationToken ct = default);

    /// <summary>从相册选择照片。</summary>
    Task<CapturedMedia?> PickPhotoAsync(
        MediaCaptureOptions options,
        CancellationToken ct = default);

    /// <summary>从相册选择视频。</summary>
    Task<CapturedMedia?> PickVideoAsync(
        MediaCaptureOptions options,
        CancellationToken ct = default);
}
