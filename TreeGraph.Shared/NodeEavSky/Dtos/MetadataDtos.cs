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
    public string? RefCompositeTypeId { get; set; }
    public string? RefTableDefinitionId { get; set; }

    public string? RefOptionSetId { get; set; }
    public string? DefaultValue { get; set; }

    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }
}

public class CreateCompositeTypeRequest
{
    public string TypeName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public class CreateCompositeFieldRequest
{
    public string FieldName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DataType { get; set; } = "string";
    public string? RefOptionSetId { get; set; }
    public bool IsArray { get; set; }
    public bool IsRequired { get; set; }
    public bool IsSearchable { get; set; }
    public bool IsSortable { get; set; }
    public int DisplayOrder { get; set; }
    public string? DefaultValue { get; set; }
    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }
}

public class CreateCustomTableRequest
{
    public string TableName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int DisplayOrder { get; set; }

    /// <summary>时序记录表：创建时服务端预置时间维度列（第 1 列日期、可选第 2 列时间），此后锁定。</summary>
    public bool IsRecordTable { get; set; }

    /// <summary>时序记录表是否包含时间列（仅 IsRecordTable = true 时生效，默认 true）。</summary>
    public bool HasTimeColumn { get; set; } = true;
}

public class CreateTableColumnRequest
{
    public string ColumnName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DataType { get; set; } = "string";
    /// <summary>single_choice 可选：引用选项集；为空则使用内联 AllowedValues。</summary>
    public string? RefOptionSetId { get; set; }
    public bool IsRequired { get; set; }
    public bool IsSearchable { get; set; }
    public bool IsSortable { get; set; }
    public bool IsUnique { get; set; }
    /// <summary>是否在行列表默认展示（管理级配置，默认显示）。</summary>
    public bool IsListVisible { get; set; } = true;
    public int DisplayOrder { get; set; }
    public string? DefaultValue { get; set; }
    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }
}

public record CompositeTypeDetailDto(
    string CompositeTypeId,
    string TypeName,
    string DisplayName,
    int Version,
    IReadOnlyList<CompositeFieldDetailDto> Fields,
    int DisplayOrder = 0);

public record CompositeFieldDetailDto(
    string FieldId,
    string FieldName,
    string DisplayName,
    string DataType,
    string? RefCompositeTypeId,
    bool IsArray,
    bool IsRequired,
    bool IsSearchable,
    bool IsSortable,
    int DisplayOrder,
    string? DefaultValue,
    JsonElement? AllowedValues,
    JsonElement? ValidationRule,
    string? RefOptionSetId = null,
    string? OptionSetName = null,
    string? OptionSetDisplayName = null);

public class UpdateCompositeTypeRequest
{
    public string? DisplayName { get; set; }
    public int? DisplayOrder { get; set; }
}

public class UpdateCompositeFieldRequest
{
    public string? DisplayName { get; set; }
    public bool? IsRequired { get; set; }
    public bool? IsSearchable { get; set; }
    public bool? IsSortable { get; set; }
    public int? DisplayOrder { get; set; }
    public string? DefaultValue { get; set; }
    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }

    public string? RefOptionSetId { get; set; }
    public bool ClearRefOptionSetId { get; set; }
}

public record CustomTableDetailDto(
    string TableDefinitionId,
    string TableName,
    string DisplayName,
    int Version,
    int DisplayOrder,
    IReadOnlyList<CustomTableColumnDto> Columns,
    bool IsRecordTable = false,
    bool HasTimeColumn = false);

public record CustomTableColumnDto(
    string ColumnId,
    string ColumnName,
    string DisplayName,
    string DataType,
    string? RefCompositeTypeId,
    bool IsRequired,
    bool IsSearchable,
    bool IsSortable,
    bool IsUnique,
    int DisplayOrder,
    string? DefaultValue,
    JsonElement? AllowedValues,
    JsonElement? ValidationRule,
    bool IsListVisible = true,
    string? RefOptionSetId = null,
    string? OptionSetName = null,
    string? OptionSetDisplayName = null);

public class UpdateCustomTableRequest
{
    public string? DisplayName { get; set; }
    public int? DisplayOrder { get; set; }
}

public class UpdateTableColumnRequest
{
    public string? DisplayName { get; set; }
    public bool? IsRequired { get; set; }
    public bool? IsSearchable { get; set; }
    public bool? IsSortable { get; set; }
    public bool? IsUnique { get; set; }
    public bool? IsListVisible { get; set; }
    public int? DisplayOrder { get; set; }
    public string? DefaultValue { get; set; }
    public JsonElement? AllowedValues { get; set; }
    public JsonElement? ValidationRule { get; set; }
    /// <summary>single_choice 引用选项集；null=不修改，空串=清空（改用内联选项）。</summary>
    public string? RefOptionSetId { get; set; }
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
    string? RefCompositeTypeId,
    string? CompositeTypeName,
    string? CompositeTypeDisplayName,
    string? RefTableDefinitionId,
    string? TableName,
    string? TableDisplayName,
    bool IsRecordMode,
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

    public string? RefCompositeTypeId { get; set; }
    public string? RefTableDefinitionId { get; set; }
    public string? RefOptionSetId { get; set; }

    public bool ClearRefCompositeTypeId { get; set; }
    public bool ClearRefTableDefinitionId { get; set; }
    public bool ClearRefOptionSetId { get; set; }
}
