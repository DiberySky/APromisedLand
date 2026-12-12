using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky.Abstractions;

namespace TreeGraph.Shared.TreeEavSky.Entities;

/// <summary>
/// 信息树节点（多根独立树，表 info_trees，不播种，初始为空）。
/// 与空间无关：不入图数据库、不维护边；根节点列表由用户自行维护（新建/编辑/删除根）。
/// </summary>
public class InfoTree : ITreeNodeBase<InfoTree>
{
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>共享主键导航：宿主 Id 即 nodes.id，名称唯一真源在 Node.Name。</summary>
    [JsonIgnore]
    public Node? Node { get; set; }

    private string? _inputName;

    /// <summary>名称（非映射列）：运行时读穿 Node.Name；入参绑定时通过 setter 暂存（Create 时写入 nodes）。</summary>
    [NotMapped]
    public string? Name
    {
        get => Node?.Name ?? _inputName;
        set => _inputName = value;
    }

    public string? ParentId { get; set; }
    public string? Description { get; set; }
    public bool CanHaveChildren { get; set; }
    public int SortOrder { get; set; }
    public bool HasChildren { get; set; }

    /// <summary>父节点导航属性；JSON 忽略，避免 TreeNodeDto.Value 序列化时循环引用。</summary>
    [JsonIgnore]
    public InfoTree? Parent { get; set; }
}
