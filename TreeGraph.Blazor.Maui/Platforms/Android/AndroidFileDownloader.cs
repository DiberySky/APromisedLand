#if ANDROID
using Microsoft.Extensions.Logging;
using TreeGraph.Blazor.Shared.Platform;
using Stream = System.IO.Stream;

namespace TreeGraph.Blazor.Maui.Platforms.Android;

/// <summary>
/// Android 原生文件下载：将内存流写入公共 Downloads 目录，绕过 WebView 不处理
/// Blob / &lt;a download&gt; 下载的问题（MAUI BlazorWebView 默认未注册 DownloadListener）。
///
/// API 29+ 走 MediaStore Downloads collection，无需存储权限；
/// API 24-28 走公共目录直写（依赖 WRITE_EXTERNAL_STORAGE，失败则回退 JS）。
/// </summary>
public sealed class AndroidFileDownloader : IPlatformFileDownloader
{
    private readonly ILogger<AndroidFileDownloader>? _logger;

    public AndroidFileDownloader(ILogger<AndroidFileDownloader>? logger = null) => _logger = logger;

    public async Task<bool> SaveAsync(string fileName, Stream content, CancellationToken ct = default)
    {
        var context = Microsoft.Maui.ApplicationModel.Platform.AppContext;
        var resolver = context?.ContentResolver;
        if (resolver is null) return false;

        try
        {
            var displayName = SanitizeFileName(fileName);
            var ext = System.IO.Path.GetExtension(displayName).TrimStart('.');
            var mimeType = string.IsNullOrEmpty(ext)
                ? "application/octet-stream"
                : global::Android.Webkit.MimeTypeMap.Singleton?.GetMimeTypeFromExtension(ext) ?? "application/octet-stream";

            // OperatingSystem 版本判断可被平台分析器识别，避免 CA1416（API 29+ 专用成员）。
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                // API 29+: MediaStore Downloads，无需存储权限
                var values = new global::Android.Content.ContentValues();
                values.Put(global::Android.Provider.MediaStore.IMediaColumns.DisplayName, displayName);
                values.Put(global::Android.Provider.MediaStore.IMediaColumns.MimeType, mimeType);
                values.Put(global::Android.Provider.MediaStore.IMediaColumns.RelativePath,
                    global::Android.OS.Environment.DirectoryDownloads);

                var uri = resolver.Insert(global::Android.Provider.MediaStore.Downloads.ExternalContentUri, values);
                if (uri is null) return false;

                var os = resolver.OpenOutputStream(uri);
                if (os is null) return false;
                await using (os)
                {
                    await content.CopyToAsync(os, 81920, ct);
                }

                var storedName = QueryDisplayName(context!, uri) ?? displayName;
                global::Android.Media.MediaScannerConnection.ScanFile(
                    context, new string[] { storedName }, new string[] { mimeType }, null);
                _logger?.LogInformation("Android 下载已保存到 Downloads: {Name}", displayName);
                return true;
            }
            else
            {
                // API 24-28: 公共目录直写
                var dir = global::Android.OS.Environment.GetExternalStoragePublicDirectory(
                    global::Android.OS.Environment.DirectoryDownloads);
                if (dir is null) return false;
                dir.Mkdirs();
                var target = System.IO.Path.Combine(dir.AbsolutePath, displayName);
                await using var fs = new System.IO.FileStream(target, System.IO.FileMode.Create, System.IO.FileAccess.Write);
                await content.CopyToAsync(fs, 81920, ct);

                global::Android.Media.MediaScannerConnection.ScanFile(
                    context, new string[] { target }, new string[] { mimeType }, null);
                _logger?.LogInformation("Android 下载已保存到 Downloads: {Path}", target);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Android 原生保存失败: {Name}", fileName);
            return false;
        }
    }

    private static string SanitizeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "download";
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        var sanitized = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return sanitized.Length > 0 ? sanitized : "download";
    }

    private static string? QueryDisplayName(global::Android.Content.Context context, global::Android.Net.Uri uri)
    {
        try
        {
            var resolver = context.ContentResolver;
            if (resolver is null) return null;

            using var cursor = resolver.Query(uri, null, null, null, null);
            if (cursor is { } c && c.MoveToFirst())
            {
                var idx = c.GetColumnIndex(global::Android.Provider.MediaStore.IMediaColumns.DisplayName);
                if (idx >= 0) return c.GetString(idx);
            }
        }
        catch
        {
            // 忽略查询失败，返回 null 由调用方回退用原文件名
        }
        return null;
    }
}
#endif
