using TreeGraph.Blazor.Shared.MediaCapture;

namespace TreeGraph.Blazor.Maui.MediaCapture;

/// <summary>
/// 基于 MAUI MediaPicker 的拍照/录像实现。本轮不配置 iOS，仅在 Android/Windows 暴露能力。
/// </summary>
public sealed class MauiMediaCaptureService : IMediaCaptureService
{
    public bool IsPhotoSupported =>
        DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.WinUI;

    public bool IsVideoSupported =>
        DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.WinUI;

    public bool IsPhotoPickSupported =>
        DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.WinUI;

    public bool IsVideoPickSupported =>
        DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.WinUI;

    public async Task<CapturedMedia?> CapturePhotoAsync(
        MediaCaptureOptions options, CancellationToken ct = default)
    {
        EnsureSupported(IsPhotoSupported, "拍照");
        await EnsureCameraPermissionAsync(ct);

        var result = await MediaPicker.Default.CapturePhotoAsync();
        return result is null ? null : await ToCapturedMediaAsync(result, MediaSourceNames.Photo, ct);
    }

    public async Task<CapturedMedia?> CaptureVideoAsync(
        MediaCaptureOptions options, CancellationToken ct = default)
    {
        EnsureSupported(IsVideoSupported, "录像");
        await EnsureVideoPermissionsAsync(ct);

        var result = await MediaPicker.Default.CaptureVideoAsync();
        return result is null ? null : await ToCapturedMediaAsync(result, MediaSourceNames.Video, ct);
    }

    public async Task<CapturedMedia?> PickPhotoAsync(
        MediaCaptureOptions options, CancellationToken ct = default)
    {
        EnsureSupported(IsPhotoPickSupported, "上传照片");

        // 新 API 为多选返回列表，本服务保持单选语义，取第一项
        var results = await MediaPicker.Default.PickPhotosAsync();
        var result = results.FirstOrDefault();
        return result is null ? null : await ToCapturedMediaAsync(result, MediaSourceNames.Photo, ct);
    }

    public async Task<CapturedMedia?> PickVideoAsync(
        MediaCaptureOptions options, CancellationToken ct = default)
    {
        EnsureSupported(IsVideoPickSupported, "上传视频");

        var results = await MediaPicker.Default.PickVideosAsync();
        var result = results.FirstOrDefault();
        return result is null ? null : await ToCapturedMediaAsync(result, MediaSourceNames.Video, ct);
    }

    private static void EnsureSupported(bool supported, string action)
    {
        if (!supported)
            throw new NotSupportedException($"当前平台不支持{action}。");
    }

    private static async Task EnsureCameraPermissionAsync(CancellationToken ct)
    {
        if (DeviceInfo.Platform != DevicePlatform.Android) return;
        var status = await Permissions.RequestAsync<Permissions.Camera>();
        EnsureGranted(status, "相机");
    }

    private static async Task EnsureVideoPermissionsAsync(CancellationToken ct)
    {
        if (DeviceInfo.Platform != DevicePlatform.Android) return;

        var camera = await Permissions.RequestAsync<Permissions.Camera>();
        EnsureGranted(camera, "相机");

        var mic = await Permissions.RequestAsync<Permissions.Microphone>();
        EnsureGranted(mic, "麦克风");
    }

    private static void EnsureGranted(PermissionStatus status, string name)
    {
        if (status != PermissionStatus.Granted)
            throw new UnauthorizedAccessException($"{name}权限被拒绝，无法拍摄。");
    }

    private static async Task<CapturedMedia> ToCapturedMediaAsync(
        FileResult result, string mediaSource, CancellationToken ct)
    {
        var path = result.FullPath;
        long size = 0;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            size = new FileInfo(path).Length;

        if (size == 0)
        {
            await using var stream = await result.OpenReadAsync();
            size = stream.Length;
        }

        return new CapturedMedia
        {
            FileName = result.FileName,
            ContentType = GuessContentType(result.FileName, mediaSource),
            Size = size,
            LocalPath = path,
            MediaSource = mediaSource,
            CapturedAt = DateTimeOffset.UtcNow,
            OpenReadStream = () => OpenStream(result, path),
        };
    }

    private static Stream OpenStream(FileResult result, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            return File.OpenRead(path);
        return result.OpenReadAsync().GetAwaiter().GetResult();
    }

    private static string GuessContentType(string fileName, string mediaSource)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".heic" => "image/heic",
            ".webp" => "image/webp",
            ".mp4" => "video/mp4",
            ".mov" => "video/quicktime",
            ".webm" => "video/webm",
            _ => mediaSource == MediaSourceNames.Video ? "video/mp4" : "image/jpeg",
        };
    }
}
