using TreeGraph.Shared.FileStorageSky.Contracts;   // ★ DTO 已迁移到 Shared

/// <summary>
/// 下载结果：包含内容流、元数据、以及 Range 响应的响应头信息。
/// Controller 需要后者来正确设置 206 响应头。
/// </summary>
public sealed record DownloadResult(
    Stream Content,
    FileMetadataDto Metadata,
    long? ContentLength,
    long? TotalLength,
    string? ContentRange);

public interface IFileMetadataService
{
    Task<IReadOnlyList<FileMetadataDto>> ListAsync(
        int skip, int take, CancellationToken ct);

    Task<IReadOnlyList<FileMetadataDto>> ListByHostAsync(
        string hostType, string hostId, int skip, int take, CancellationToken ct);

    Task<FileMetadataDto?> GetByIdAsync(Guid id, CancellationToken ct);

    Task<FileMetadataDto?> GetByDocIdAsync(
        string docId, int? version, CancellationToken ct);

    /// <summary>
    /// 下载（支持 Range 断点续传）。
    /// Range 越界时抛 <see cref="TreeGraph.FileStorageApi.Storage.RangeNotSatisfiableException"/>。
    /// 对象不存在或不属于当前租户返回 null。
    /// </summary>
    Task<DownloadResult?> DownloadAsync(
        Guid id, long? rangeStart, long? rangeEnd, CancellationToken ct);

    Task<bool> DeleteAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// 按 docId + 可选 version 删除。EAV 级联删除时调用——
    /// EAV 的 value_file_meta 里存了 docId + version，不需要先查 metadata Id。
    /// version 为 null 时删该 docId 的最新版本。
    /// </summary>
    Task<bool> DeleteByDocIdAsync(string docId, int? version, CancellationToken ct);

    /// <summary>
    /// 列出未删除文档的 docId（跨租户），可按宿主类型过滤。
    /// 供 TreeGraph.Api 的 OrphanedFileCleanupService 做差集对比（EAV ↔ FileStorageApi）：
    /// 只应传 "eav-binding"（payload 引用的文件），否则核查照片等非 payload 宿主会被误判为孤儿；
    /// 已删除记录不再返回，避免清理服务反复重删同一批记录。
    /// </summary>
    Task<List<string>> GetAllDocIdsAsync(string? hostType, CancellationToken ct);
}