namespace TreeGraph.Shared.NodeEavSky;

/// <summary>
/// 实体类型种类（entity_type_catalog.kind）。
/// 表格 / 组合不再是属性数据类型，而是「实体类型」自身的一种形态：
///   - manual    普通实体类型：宿主节点上最多一份实例
///   - table     表格类型：宿主节点上最多一个表实例，行存 table_row
///   - composite 组合类型：宿主节点上最多一份实例（1:1）
/// 字段/列就是该实体类型的属性定义，统一存 attribute_catalog。
/// </summary>
public static class EntityTypeKinds
{
    public const string Manual = "manual";
    public const string Table = "table";
    public const string Composite = "composite";
    public const string File = "file";
    public const string Location = "location";
    public const string OrgArchitecture = "org_architecture";
    public const string SpecModel = "spec_model";

    public static readonly HashSet<string> All =
        new(StringComparer.Ordinal)
        { Manual, Table, Composite, File, Location, OrgArchitecture, SpecModel };

    public static bool IsValid(string? kind)
        => !string.IsNullOrWhiteSpace(kind) && All.Contains(kind);

    /// <summary>是否表格类型（行存 table_row，不再是多条绑定）。</summary>
    public static bool IsTable(string? kind)
        => string.Equals(kind, Table, StringComparison.Ordinal);

    /// <summary>是否「单值专用实体」：文件 / 定位 / 组织架构 / 规格型号。数据按绑定 entity_id 存 binding_payload。</summary>
    public static bool IsPayload(string? kind)
        => string.Equals(kind, File, StringComparison.Ordinal)
           || string.Equals(kind, Location, StringComparison.Ordinal)
           || string.Equals(kind, OrgArchitecture, StringComparison.Ordinal)
           || string.Equals(kind, SpecModel, StringComparison.Ordinal);
}

/// <summary>EAV 类型层级。</summary>
public enum EavTypeLayer
{
    /// <summary>标量叶子：值直接存 attribute_values 各类型列。</summary>
    Scalar,

    /// <summary>引用叶子：叶子值，但依赖外部定义（选项集）。</summary>
    RefLeaf,

    /// <summary>特殊叶子：值走独立存储通道（文件/坐标表/属性树）。</summary>
    SpecialLeaf,
}

/// <summary>类型所需的引用定义种类。</summary>
public enum EavRefKind
{
    None,
    OptionSet,
}

/// <summary>单个 dataType 的元数据：层级 / 引用需求。</summary>
public record EavDataTypeInfo(string Value, EavTypeLayer Layer, EavRefKind Ref);

/// <summary>
/// EAV 数据类型目录：属性只能是「值类型」。
/// 表格（多行）与组合（1:1 结构）改由实体类型 Kind 表达，见 <see cref="EntityTypeKinds"/>。
/// </summary>
public static class EavDataTypes
{
    public const string String = "string";
    public const string Int = "int";
    public const string Decimal = "decimal";
    public const string Bool = "bool";
    public const string Datetime = "datetime";
    public const string Date = "date";
    public const string Time = "time";
    public const string Json = "json";
    public const string SingleChoice = "single_choice";

    /// <summary>
    /// 属性树：引用类型。保存该属性时自动在 eav_trees 建专属 rootNode，
    /// 值（ValueString）存该 rootNode Id；维护该属性即维护这棵一比一 EAV 树。
    /// 删除守卫：rootNode 有子节点时禁止删属性/摘挂载。
    /// </summary>
    public const string PropertyTree = "property_tree";

    /// <summary>
    /// 全部 10 个值类型；插入顺序即前端下拉展示顺序。
    /// 文件 / 定位 / 组织架构不再是值类型，改由实体类型 Kind + 绑定 payload 表达。
    /// </summary>
    public static readonly IReadOnlyDictionary<string, EavDataTypeInfo> Catalog =
        new Dictionary<string, EavDataTypeInfo>(StringComparer.Ordinal)
        {
            [String]       = new(String,       EavTypeLayer.Scalar,      EavRefKind.None),
            [Int]          = new(Int,          EavTypeLayer.Scalar,      EavRefKind.None),
            [Decimal]      = new(Decimal,      EavTypeLayer.Scalar,      EavRefKind.None),
            [Bool]         = new(Bool,         EavTypeLayer.Scalar,      EavRefKind.None),
            [Datetime]     = new(Datetime,     EavTypeLayer.Scalar,      EavRefKind.None),
            [Date]         = new(Date,         EavTypeLayer.Scalar,      EavRefKind.None),
            [Time]         = new(Time,         EavTypeLayer.Scalar,      EavRefKind.None),
            [SingleChoice] = new(SingleChoice, EavTypeLayer.RefLeaf,     EavRefKind.OptionSet),
            [PropertyTree] = new(PropertyTree, EavTypeLayer.SpecialLeaf, EavRefKind.None),
            [Json]         = new(Json,         EavTypeLayer.Scalar,      EavRefKind.None),
        };

    /// <summary>全部类型（由目录派生）。</summary>
    public static readonly HashSet<string> All = [.. Catalog.Keys];

    /// <summary>取类型元数据；未知类型抛 KeyNotFoundException（调用方先用 All/Catalog 校验）。</summary>
    public static EavDataTypeInfo InfoOf(string dataType) => Catalog[dataType];

    public static bool IsContainer(string dataType)
        => Catalog.TryGetValue(dataType, out var info)
           && info.Layer == EavTypeLayer.SpecialLeaf
           && dataType == PropertyTree;

    /// <summary>
    /// 是否可被「属性级引用（变量）」直接引用：
    /// 仅标量与引用叶子（single_choice）；property_tree 等特殊叶子不允许。
    /// </summary>
    public static bool IsStandaloneReferencable(string dataType)
        => Catalog.TryGetValue(dataType, out var info)
           && info.Layer is EavTypeLayer.Scalar or EavTypeLayer.RefLeaf;
}

/// <summary>
/// 属性级引用（变量）使用的伪实体类型。
///
/// 独立属性不属于任何业务实体类型，统一登记在 attribute_catalog 的这个伪类型下；
/// 宿主通过 inode_attribute 直接引用单个属性定义，无需先创建实体类型。
/// 该名称以下划线开头，用户无法通过「实体类型管理」创建同名类型。
/// </summary>
public static class StandaloneAttributes
{
    public const string EntityType = "__standalone__";

    /// <summary>UI 展示用语。</summary>
    public const string DisplayLabel = "属性";
}
