using System.Text.Json;

namespace TreeGraph.Shared.NodeEavSky.Dtos;

/// <summary>创建实体类型（POST api/eav/entity-types）</summary>
public class CreateEntityTypeRequest
{
    /// <summary>
    /// 可选。不传时服务端自动生成 `et_` + 12 位 hex（如 et_3f9a2b1c8d4e）。
    /// 保留字段用于脚本 / 工具导入时指定标识。
    /// </summary>
    public string? EntityType { get; set; }

    public string DisplayName { get; set; } = "";
    public string? Description { get; set; }
    public int DisplayOrder { get; set; }

    /// <summary>manual / table / composite，默认 manual。</summary>
    public string Kind { get; set; } = "manual";

    /// <summary>时序记录表（仅 Kind = table 有效）：首列日期、可选次列时间。</summary>
    public bool IsRecordTable { get; set; }

    /// <summary>时序表是否包含时间列（仅 IsRecordTable = true 有效，默认 true）。</summary>
    public bool HasTimeColumn { get; set; } = true;

    /// <summary>文件约束（仅 Kind = file 有效）：fileCategory / allowedExtensions / maxSizeBytes。</summary>
    public JsonElement? ValidationRule { get; set; }
}

/// <summary>更新实体类型（PUT api/eav/entity-types/{id}）</summary>
public class UpdateEntityTypeRequest
{
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
    public int? DisplayOrder { get; set; }

    /// <summary>文件约束（仅 Kind = file 有效）；null 表示清空。</summary>
    public JsonElement? ValidationRule { get; set; }
}

/// <summary>实体类型详情（GET api/eav/entity-types/{id}）</summary>
public record EntityTypeDetailDto(
    string EntityTypeId,
    string EntityType,
    string DisplayName,
    string? Description,
    int DisplayOrder,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int AttributeCount,
    string Kind = "manual",
    bool IsRecordTable = false,
    bool HasTimeColumn = false,
    JsonElement? ValidationRule = null);
