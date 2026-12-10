namespace TreeGraph.Blazor.Shared.Common;

/// <summary>
/// 统一上传源：兼容浏览器 InputFile、MAUI 拍摄结果和本地待上传文件。
/// </summary>
public interface IUploadSource
{
    string FileName { get; }
    string ContentType { get; }
    long Size { get; }

    /// <summary>打开可重复读取的文件流。调用方负责释放。</summary>
    Stream OpenReadStream();
}
