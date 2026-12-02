namespace TreeGraph.Persistence.NodeEavSky.Entities;

/// <summary>
/// 表格行（表实例的子项）。
///
/// 表实例 = 宿主上 kind=table 的一条 inode_entity 绑定，
/// 其 <see cref="InodeEntity.EntityId"/> 即本表的 <see cref="TableEntityId"/>。
/// 行自身是一个 EAV 实体：<see cref="RowEntityId"/> 作为 attribute_values.entity_id，
/// 属性列来自表实例的 EntityType（attribute_catalog）。
///
/// 行不设名字，顺序由 <see cref="DisplayOrder"/> 表达；
/// 行也可以作为其它绑定的宿主（inode_entity.inode_id = RowEntityId），
/// 删除行前由服务层检查是否存在绑定引用。
/// </summary>
public class TableRow
{
    /// <summary>行实体 ID（GUID 字符串），行主键，同时是属性值的 entity_id。</summary>
    public string RowEntityId { get; set; } = "";

    /// <summary>所属表实例的实体 ID（= inode_entity.entity_id）。</summary>
    public string TableEntityId { get; set; } = "";

    /// <summary>行显示顺序（同表内升序）。</summary>
    public int DisplayOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}