namespace TreeGraph.Blazor.Shared.Platform;

/// <summary>
/// 平台原生文件下载器：将已缓冲到内存的文件流直接写入宿主平台可访问的存储位置。
///
/// 用途：MAUI Android 等宿主的 WebView 默认不处理 JS 触发的 Blob/&lt;a download&gt; 下载，
/// 文件无法落盘。此时由宿主原生保存到公共目录（如 Downloads），绕过 WebView 下载机制。
///
/// 约定：
///   - 返回 true  ：已原生处理，调用方无需再回退 JS downloadFromStream。
///   - 返回 false 或未注册：调用方回退到 JS 兼容路径（Windows WebView2 / 浏览器可用）。
/// </summary>
public interface IPlatformFileDownloader
{
    /// <param name="fileName">建议保存的文件名（含扩展名）。</param>
    /// <param name="content">已定位到起始位置的文件内容流。</param>
    Task<bool> SaveAsync(string fileName, Stream content, CancellationToken ct = default);
}
