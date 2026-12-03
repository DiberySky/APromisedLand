namespace TreeGraph.Persistence.NodeEavSky.Entities;

using System.Text.Json;

/// <summary>
/// 实体类型目录（独立于属性定义）。
///
/// ★ 实体类型是唯一容器：普通实体 / 表格 / 组合全部落在这张表，
///   以 <see cref="Kind"/> 区分；表格列与组合字段就是本类型的属性定义
///   （attribute_catalog.entity_type = 本类型），不再有独立的表/组合定义表。
/// </summary>
public class EntityTypeDefinition
{
    public string EntityTypeId { get; set; } = "";
    public string EntityType { get; set; } = "";         // "UnitTree"
    public string DisplayName { get; set; } = "";        // "单位树"
    public string? Description { get; set; }             // 说明

    /// <summary>manual / table / composite，见 TreeGraph.Shared.NodeEavSky.EntityTypeKinds。</summary>
    public string Kind { get; set; } = "manual";

    /// <summary>时序记录表（仅 Kind = table 有效）：首列日期、可选次列时间，列顺序锁定。</summary>
    public bool IsRecordTable { get; set; }

    /// <summary>时序表是否包含时间列（仅 IsRecordTable = true 有效）。</summary>
    public bool HasTimeColumn { get; set; }

    /// <summary>文件约束（JSON 对象，仅 Kind = file 有效），映射 jsonb。</summary>
    public JsonDocument? ValidationRule { get; set; }

    public int DisplayOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
