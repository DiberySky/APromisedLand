namespace TreeGraph.Blazor.Shared.Common;

/// <summary>
/// 基于流工厂的通用上传源，可包装 MAUI 拍摄结果或本地待上传文件。
/// </summary>
public sealed class StreamUploadSource : IUploadSource
{
    private readonly Func<Stream> _openStream;

    public StreamUploadSource(
        string fileName,
        string contentType,
        long size,
        Func<Stream> openStream)
    {
        FileName = fileName;
        ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;
        Size = size;
        _openStream = openStream;
    }

    public string FileName { get; }
    public string ContentType { get; }
    public long Size { get; }

    public Stream OpenReadStream() => _openStream();
}
