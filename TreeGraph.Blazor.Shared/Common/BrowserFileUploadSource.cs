using Microsoft.AspNetCore.Components.Forms;

namespace TreeGraph.Blazor.Shared.Common;

/// <summary>
/// 浏览器 InputFile 选中文件的上传源。
/// </summary>
public sealed class BrowserFileUploadSource : IUploadSource
{
    private const long MaxAllowedSize = 2L * 1024 * 1024 * 1024;
    private readonly IBrowserFile _file;

    public BrowserFileUploadSource(IBrowserFile file) => _file = file;

    public string FileName => _file.Name;
    public string ContentType => string.IsNullOrWhiteSpace(_file.ContentType)
        ? "application/octet-stream"
        : _file.ContentType;
    public long Size => _file.Size;

    public Stream OpenReadStream() => _file.OpenReadStream(MaxAllowedSize);
}
