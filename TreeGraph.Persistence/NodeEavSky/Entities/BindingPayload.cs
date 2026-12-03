namespace TreeGraph.Persistence.NodeEavSky.Entities;

/// <summary>
/// 单值专用实体（Kind = file / location）的绑定数据。
///
/// 一条记录对应 inode_entity 的一条绑定：entity_id 即绑定的实体 Id。
/// payload 为 JSON 对象：
///   - file     → { file: { docId, fileName, contentType, size, sha256, version, status } }
///   - location → { location: { latitude, longitude, label?, address?, coordinateSystem } }
/// </summary>
public class BindingPayload
{
    public string EntityId { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}