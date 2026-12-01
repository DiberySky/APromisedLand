using System.Text.Json;

namespace TreeGraph.Persistence.NodeEavSky.Entities;

/// <summary>自定义表结构定义（1:N，多行结构；列结构由 CustomTableColumn 定义）</summary>
public class CustomTableDefinition
{
    public string TableDefinitionId { get; set; } = "";
    public string TableName { get; set; } = "";       // "certifications"、"education"
    public string DisplayName { get; set; } = "";     // "认证证书"、"教育经历"
    public int Version { get; set; } = 1;
    public int DisplayOrder { get; set; }

    /// <summary>
    /// 时序记录专属表（创建 record 属性时自动建立）：
    /// 活动列按 DisplayOrder 排序后，前 (HasTimeColumn ? 2 : 1) 列为时间维度列，
    /// 一律锁定（不可删、不可调顺序）；业务列自由增删改。
    /// </summary>
    public bool IsRecordTable { get; set; }

    /// <summary>时序结构是否包含时间列（创建时勾选，定死不可改；第 1 列恒为日期列）。</summary>
    public bool HasTimeColumn { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<CustomTableColumn> Columns { get; set; } = new();
}

/// <summary>自定义表列定义（任意基础类型或 composite）</summary>
public class CustomTableColumn
{
    public string ColumnId { get; set; } = "";
    public string TableDefinitionId { get; set; } = "";
    public string ColumnName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DataType { get; set; } = "string";

    /// <summary>当 DataType = "composite" 时指向嵌套组合类型</summary>
    public string? RefCompositeTypeId { get; set; }
    public CompositeTypeDefinition? RefCompositeType { get; set; }

    /// <summary>当 DataType = "single_choice" 时引用的选项集；为空表示使用内联 AllowedValues。</summary>
    public string? RefOptionSetId { get; set; }
    public OptionSet? RefOptionSet { get; set; }

    public bool IsRequired { get; set; }
    public bool IsSearchable { get; set; }
    public bool IsSortable { get; set; }
    public bool IsUnique { get; set; }                // 列内唯一（如"证书名"不重复）

    /// <summary>是否在行列表默认展示该列（管理级配置，全局生效、不分设备与人员）。</summary>
    public bool IsListVisible { get; set; } = true;
    public int DisplayOrder { get; set; }
    public JsonDocument? ValidationRule { get; set; }
    public JsonDocument? AllowedValues { get; set; }
    public string? DefaultValue { get; set; }

    // ★ 方案A：计量单位不再结构化存储；如需标注单位，以 "-单位" 追加到 DisplayName。

    public CustomTableDefinition Table { get; set; } = null!;
}
