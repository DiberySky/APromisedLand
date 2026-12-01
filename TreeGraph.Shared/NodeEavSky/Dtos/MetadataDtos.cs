using System.Text.Json;

namespace TreeGraph.Shared.NodeEavSky.Dtos;

public class CreateAttributeRequest
{
    public string EntityType { get; set; } = "";

    /// <summary>
    /// 内部标识（JSON key）。可选：
    ///   - null / 空：服务端自动生成 `attr_` + 12 位 hex（如 attr_3f9a2b1c8d4e）
    ///   - 非空：必须以字母开头，只含字母、数字、下划线
    ///
    /// 提示：属性名会出现在 JSON key / 查询过滤 / 审计日志 / 导出列名里，
    /// 如需与外部系统对接，建议显式指定可读的英文标识（如 screen_size）。
    /// </summary>
    public string? AttributeName { get; set; }

    public string DisplayName { get; set; } = "";
    public string DataType { get; set; } = "string";
    public bool IsRequired { get; set; }
    public bool IsSearchable { get; set; }
    public bool IsSortable { get; set; }
    /// <summary>是否在列表表格默认展示（管理级配置，默认显示）。</summary>
    public bool IsListVisible { get; set; } = true;
    public int DisplayOrder { get; set; }

    public string? RefOptionSetId { get; set; }
    public string? DefaultValue { get; set; }

    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }
}

public record AttributeDetailDto(
    string AttributeId,
    string EntityType,
    string AttributeName,
    string DisplayName,
    string DataType,
    bool IsRequired,
    bool IsSearchable,
    bool IsSortable,
    int Version,
    int DisplayOrder,
    string? DefaultValue,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    JsonElement? AllowedValues,
    JsonElement? ValidationRule,
    string? RefOptionSetId,
    string? OptionSetName,
    string? OptionSetDisplayName,
    bool IsListVisible = true);

public class UpdateAttributeRequest
{
    public string? DisplayName { get; set; }
    public bool? IsRequired { get; set; }
    public bool? IsSearchable { get; set; }
    public bool? IsSortable { get; set; }
    public bool? IsListVisible { get; set; }
    public int? DisplayOrder { get; set; }
    public string? DefaultValue { get; set; }
    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }

    public string? RefOptionSetId { get; set; }

    public bool ClearRefOptionSetId { get; set; }
}
