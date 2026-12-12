using System.Text.Json;

namespace TreeGraph.Shared.NodeEavSky.Dtos;

/// <summary>
/// iNode 下的类型卡片（UI 展示用）。
/// </summary>
public record InodeTypeCardDto(
    string EntityType,                    // 类型名，如 "CategoryTree"
    string DisplayName,                   // 中文显示名
    string? EntityTypeId,                 // 对应 entity_type_catalog 的 ID（可空）
    string? Description,
    bool HasEntity,                       // 该类型下是否已存在命名绑定
    DateTimeOffset? EntityUpdatedAt,
    int BindingCount = 0,                 // 该类型下的命名绑定数量（表格 = 行数）
    string Kind = "manual");              // manual / table / composite

/// <summary>
/// iNode 下的命名绑定概要（列表项 / 下拉切换用）。
///
/// Kind：
///   - manual / table / composite / file / location / ...：实体类型绑定
///   - attribute：属性级引用（变量），只渲染单个属性
///
/// 变量绑定额外携带 AttributeId / AttributeName / DataType / NameOverride，
/// EntityType 固定为 <c>__standalone__</c>，Name 为生效显示名（NameOverride ?? 属性显示名）。
/// </summary>
public record InodeBindingDto(
    string BindingId,
    string Name,
    string EntityType,
    string EntityId,
    int DisplayOrder,
    DateTimeOffset? UpdatedAt,
    string Kind = "manual",
    int? RowCount = null,
    JsonElement? ValidationRule = null,
    string? AttributeId = null,
    string? AttributeName = null,
    string? NameOverride = null,
    string? DataType = null,
    string? DisplayName = null);

/// <summary>
/// 表格行（table_row + 行实体的属性值）。
/// </summary>
public record TableRowDto(
    string RowEntityId,
    string TableEntityId,
    int DisplayOrder,
    DateTimeOffset CreatedAt,
    Dictionary<string, JsonElement> Properties,
    DateTimeOffset? UpdatedAt);

/// <summary>
/// 命名绑定详情（含属性值）。
/// </summary>
public record InodeBindingDetailDto(
    string BindingId,
    string Name,
    string EntityType,
    string EntityId,
    Dictionary<string, JsonElement> Properties,
    DateTimeOffset? UpdatedAt,
    string Kind = "manual",
    JsonElement? ValidationRule = null,
    string? AttributeId = null,
    string? AttributeName = null,
    string? NameOverride = null,
    string? DataType = null,
    string? DisplayName = null);

/// <summary>
/// 新建「属性级引用（变量）」请求：一次完成「建定义 + 建引用 + 写初值」。
/// 同名同类型的属性定义已存在时直接复用，不重复建定义。
/// </summary>
public class CreateAttributeBindingRequest
{
    /// <summary>必填：变量显示名（同一宿主内不可与现有绑定重名）。</summary>
    public string Name { get; set; } = "";

    /// <summary>必填：数据类型（仅标量与 single_choice）。</summary>
    public string DataType { get; set; } = "";

    /// <summary>可选：初值文本（按数据类型解析；留空则不写值）。</summary>
    public string? InitialValue { get; set; }
}

/// <summary>
/// 新建命名绑定请求。
/// </summary>
public class CreateBindingRequest
{
    /// <summary>必填：实体类型名（如 "CategoryTree"）。</summary>
    public string EntityType { get; set; } = "";

    /// <summary>
    /// 绑定名（同一 iNode 同一类型下唯一）。
    /// 表格类型创建的是表实例，名称由服务端自动取类型显示名。
    /// </summary>
    public string? Name { get; set; }
}

/// <summary>
/// 重命名绑定请求。
/// </summary>
public class RenameBindingRequest
{
    public string Name { get; set; } = "";
}

/// <summary>
/// 绑定排序请求（相邻行互换 DisplayOrder，逐条提交）。
/// </summary>
public class ReorderBindingRequest
{
    public int DisplayOrder { get; set; }
}

/// <summary>
/// 跨 iNode 查询请求。
/// </summary>
public class InodeQueryRequest
{
    /// <summary>可选：限定 iNode。null = 跨所有 iNode 查询。</summary>
    public string? InodeId { get; set; }

    /// <summary>必填：实体类型名（如 "CategoryTree"）。查询变量时填 <c>__standalone__</c>。</summary>
    public string EntityType { get; set; } = "";

    /// <summary>
    /// 可选：按属性名限定（查询变量时用于选中某个独立属性）。
    /// 仅对属性级引用（EntityType = __standalone__）生效。
    /// </summary>
    public string? AttributeName { get; set; }

    public List<AttributeFilter> Filters { get; set; } = new();

    public string? OrderByAttribute { get; set; }
    public bool OrderDescending { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>
/// 跨 iNode 查询结果项。
/// </summary>
public record InodeEntityDto(
    string InodeId,
    string EntityId,
    string EntityType,
    Dictionary<string, JsonElement> Properties,
    DateTimeOffset? UpdatedAt);
