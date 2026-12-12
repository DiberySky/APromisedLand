using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Api.NodeEavSky.Services;

namespace TreeGraph.Api.NodeSky.Services;

/// <summary>
/// nodes 注册表守卫（R3）：认领所有注册进 nodes 的节点类型
/// （四棵宿主树 / LineNode / Node）。
///
/// EAV 宿主校验 = nodes 有一行；尚未收编进 nodes 的 Line 由 LineOwnerGuard 精确认领。
/// </summary>
public sealed class NodesRegistryGuard(TreeGraphDbContext dbContext) : INodesRegistryGuard
{
    /// <summary>空串：不参与按类型精确解析，类型判定统一走 <see cref="INodesRegistryGuard"/> 分支。</summary>
    public string NodeType => string.Empty;

    public Task<bool> NodeExistsAsync(string inodeId, CancellationToken ct = default)
        => dbContext.Nodes.AnyAsync(n => n.Id == inodeId, ct);

    public Task<bool> NodeExistsOfTypeAsync(
        string nodeType, string inodeId, CancellationToken ct = default)
        => dbContext.Nodes.AnyAsync(n => n.Id == inodeId && n.HostType == nodeType, ct);

    public Task<bool> HostTypeExistsAsync(
        string nodeType, CancellationToken ct = default)
        => dbContext.Nodes.AnyAsync(n => n.HostType == nodeType, ct);

    public async Task<Dictionary<string, string>> GetNodeNamesAsync(
        IReadOnlyCollection<string> inodeIds, CancellationToken ct = default)
    {
        var rows = await dbContext.Nodes
            .AsNoTracking()
            .Where(n => inodeIds.Contains(n.Id))
            .Select(n => new { n.Id, n.Name, n.HostType })
            .ToListAsync(ct);

        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        // ① 有名字的行：直接取 nodes.name（名称唯一真源）
        var named = rows.Where(r => r.Name is not null).ToList();
        foreach (var row in named)
            result[row.Id] = row.Name!;

        // ② 关系边不再注册为节点（R6），无额外名称投影

        return result;
    }
}
