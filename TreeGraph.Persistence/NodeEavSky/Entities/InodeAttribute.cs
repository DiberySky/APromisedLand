namespace TreeGraph.Persistence.NodeEavSky.Entities;

/// <summary>
/// iNode ↔ 单个属性定义的「变量引用」。
///
/// 语义：宿主直接引用一个属性定义（如「距离」decimal），无需先创建实体类型；
/// 每条引用拥有独立的 EntityId，属性值仍写 attribute_values（entity_id = EntityId）。
///
/// 与 <see cref="InodeEntity"/> 的区别：
///   - inode_entity 引用「实体类型」，一份引用可承载该类型的全部属性；
///   - inode_attribute 只引用「一个属性」，卡片只渲染一个字段。
///
/// 约束：
///   - PK: BindingId（GUID 字符串，与类型绑定共用同一 ID 空间，前端按 BindingId 定位）
///   - UNIQUE (InodeId, AttributeId)：同一宿主同一属性只引用一次
///   - UNIQUE (EntityId)：一条属性值只属于一条引用
/// </summary>
public class InodeAttribute
{
    /// <summary>引用 ID（GUID 字符串），主键</summary>
    public string BindingId { get; set; } = "";

    /// <summary>宿主 iNode ID（GUID 字符串）</summary>
    public string InodeId { get; set; } = "";

    /// <summary>被引用的属性定义 ID（attribute_catalog.attribute_id）</summary>
    public string AttributeId { get; set; } = "";

    /// <summary>该引用私有的属性值宿主 ID（attribute_values.entity_id）</summary>
    public string EntityId { get; set; } = "";

    /// <summary>显示名覆盖（为空时使用属性定义的 DisplayName）</summary>
    public string? NameOverride { get; set; }

    /// <summary>显示顺序（与类型绑定共用宿主级序列）</summary>
    public int DisplayOrder { get; set; }

    public DateTimeOffset AttachedAt { get; set; } = DateTimeOffset.UtcNow;
}
