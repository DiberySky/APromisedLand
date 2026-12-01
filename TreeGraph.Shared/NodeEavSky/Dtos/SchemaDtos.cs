using System.Text.Json;

namespace TreeGraph.Shared.NodeEavSky.Dtos;

public sealed record OptionItemSchemaDto(
    string OptionItemId,
    string Value,
    string Label,
    int DisplayOrder,
    bool IsDefault);

public sealed record OptionSetSchemaDto(
    string OptionSetId,
    string SetName,
    string DisplayName,
    IReadOnlyList<OptionItemSchemaDto> Items);

public sealed record AttributeSchemaDto(
    string AttributeName,
    string DisplayName,
    string DataType,
    bool IsRequired,
    bool IsSearchable,
    bool IsSortable,
    int DisplayOrder,
    JsonElement? AllowedValues,
    JsonElement? ValidationRule,
    OptionSetSchemaDto? OptionSet = null,
    /// <summary>是否在列表表格默认展示该列（管理级配置）。</summary>
    bool IsListVisible = true,
    /// <summary>所属实体类型的种类（manual / table / composite），供宿主表单渲染。</summary>
    string EntityKind = "manual");
