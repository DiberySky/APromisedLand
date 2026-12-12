using TreeGraph.Persistence.Data;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky;
using TreeGraph.Shared.TreeEavSky.Entities;
using TreeGraph.Shared.TreeEavSky.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TreeGraph.Api.TreeEavSky.Services;

/// <summary>
/// 信息树服务（克隆自 SpaceTreeService，表 info_trees）。
///
/// 多根独立树：根节点列表由用户维护（GetRootNodesAsync(null) 返回全部根）。
/// 与空间无关：不入图数据库、不写 parent_of 边、删除守卫不查边；
/// 不发布 InodeChangedEvent（与部门树/规格型号树一致，不入语义搜索）。
/// </summary>
public class InfoTreeService(
    TreeGraphDbContext dbContext) : ITreeService<InfoTree>
{
    private static string BuildText(InfoTree c) => c.Name ?? string.Empty;

    public async Task<IReadOnlyList<TreeNodeDto<InfoTree>>> GetRootNodesAsync(string? rootId = null,
        CancellationToken cancellationToken = default)
    {
        List<TreeNodeDto<InfoTree>> roots = [];

        if (rootId != null)
        {
            var rootItem = await dbContext.InfoTrees
                .Include(c => c.Node)
                .FirstAsync(c => c.Id == rootId, cancellationToken);

            roots.Add(rootItem.ToNodeDto(BuildText(rootItem)));
        }
        else
        {
            var items = await dbContext.InfoTrees
                .Include(c => c.Node)
                .Where(c => c.ParentId == null)
                .OrderBy(c => c.SortOrder)
                .ToListAsync(cancellationToken);
            roots = items.Select(c => c.ToNodeDto(BuildText(c))).ToList();
        }

        foreach (var rootNode in roots)
        {
            var children = await GetChildrenAsync(rootNode.Id, cancellationToken);

            rootNode.Children = children.ToList();
            rootNode.HasChildren = rootNode.Children.Count != 0;
            rootNode.Expanded = rootNode.Children.Count != 0;

            if (rootNode.Children == null) continue;

            foreach (var child in rootNode.Children)
            {
                child.Parent = rootNode.Value;
                child.Value!.Parent = rootNode.Value;
                var grandson = await GetChildrenAsync(child.Id, cancellationToken);
                child.Children = grandson.ToList();
                child.HasChildren = grandson.Count > 0;
            }
        }

        return roots;
    }

    public async Task<IReadOnlyList<TreeNodeDto<InfoTree>>> GetChildrenAsync(string parentId,
        CancellationToken cancellationToken = default)
    {
        var childrenItems = await dbContext.InfoTrees
            .Include(c => c.Node)
            .Where(c => c.ParentId == parentId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);
        var children = childrenItems.Select(c => c.ToNodeDto(BuildText(c))).ToList();

        foreach (var child in children)
        {
            var parent = await dbContext.InfoTrees
                .Include(c => c.Node)
                .FirstAsync(c => c.Id == parentId, cancellationToken);

            child.Parent = parent;
            child.Value!.Parent = parent;

            var grandsonItems = await dbContext.InfoTrees
                .Include(c => c.Node)
                .Where(c => c.ParentId == child.Id)
                .OrderBy(c => c.SortOrder)
                .ToListAsync(cancellationToken);

            child.Children = grandsonItems.Select(c => c.ToNodeDto(BuildText(c))).ToList();
            child.HasChildren = grandsonItems.Count > 0;
        }

        return children;
    }

    /// <summary>
    /// 按 Id 读取单个节点（含父节点值，供宿主操作对话框展示父名/移动确认）。
    /// 节点不存在返回 null；Children 不填充（删除守卫用 HasChildren 标志，排序走懒加载）。
    /// </summary>
    public async Task<TreeNodeDto<InfoTree>?> GetNodeByIdAsync(string id,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.InfoTrees
            .Include(c => c.Node)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity == null) return null;

        var dto = entity.ToNodeDto(BuildText(entity));
        dto.HasChildren = await dbContext.InfoTrees
            .AnyAsync(c => c.ParentId == id, cancellationToken);

        if (!string.IsNullOrEmpty(entity.ParentId))
        {
            var parent = await dbContext.InfoTrees
                .Include(c => c.Node)
                .FirstOrDefaultAsync(c => c.Id == entity.ParentId, cancellationToken);
            dto.Parent = parent;
            if (dto.Value != null) dto.Value.Parent = parent;
        }

        return dto;
    }

    public async Task<IReadOnlyList<TreeNodeDto<InfoTree>>> QueryNodesAsync(TreeQueryParams queryParams,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.InfoTrees.Include(c => c.Node).AsQueryable();

        if (!string.IsNullOrEmpty(queryParams.ParentId))
            query = query.Where(c => c.ParentId == queryParams.ParentId);
        else if (queryParams.ParentId == null)
            query = query.Where(c => c.ParentId == null);

        if (!string.IsNullOrEmpty(queryParams.SearchTerm))
            query = query.Where(c => c.Node!.Name!.Contains(queryParams.SearchTerm));

        if (queryParams.OnlyWithChildren)
            query = query.Where(c => c.HasChildren);

        var items = await query
            .OrderBy(c => c.SortOrder)
            .Skip((queryParams.Page - 1) * queryParams.PageSize)
            .Take(queryParams.PageSize)
            .ToListAsync(cancellationToken);
        return items.Select(c => c.ToNodeDto(BuildText(c))).ToList();
    }

    public async Task<TreeNodeDto<InfoTree>?> GetFullTreeAsync(string? rootId = null,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.InfoTrees.Include(c => c.Node).AsQueryable();

        var rootEntity = string.IsNullOrEmpty(rootId)
            ? await query.OrderBy(c => c.SortOrder).FirstOrDefaultAsync(c => c.ParentId == null, cancellationToken)
            : await query.FirstOrDefaultAsync(c => c.Id == rootId, cancellationToken);
        if (rootEntity == null)
            return null;

        return rootEntity.ToNodeDto(BuildText(rootEntity));
    }

    public async Task<TreeNodeDto<InfoTree>> CreateNodeAsync(TreeNodeDto<InfoTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var id = string.IsNullOrEmpty(nodeDto.Id) ? Guid.NewGuid().ToString() : nodeDto.Id;
        var name = nodeDto.Text ?? string.Empty;

        var entity = new InfoTree
        {
            Id = id,
            ParentId = nodeDto.ParentId,
            Description = nodeDto.Value?.Description,
            SortOrder = nodeDto.SortOrder,
            CanHaveChildren = nodeDto.CanHaveChildren,
            HasChildren = false
        };

        if (!string.IsNullOrEmpty(entity.ParentId))
        {
            var parent = await dbContext.InfoTrees
                .Include(c => c.Node)
                .FirstOrDefaultAsync(c => c.Id == entity.ParentId, cancellationToken);
            if (parent is not null && !parent.CanHaveChildren)
                throw new InvalidOperationException($"父节点「{parent.Name}」不允许包含子节点");
            if (parent != null && !parent.HasChildren)
            {
                parent.HasChildren = true;
                dbContext.Update(parent);
            }
        }

        dbContext.Nodes.Add(new Node
        {
            Id = id,
            HostType = "InfoTree",
            Name = name,
        });
        await dbContext.InfoTrees.AddAsync(entity, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity.ToNodeDto(name);
    }

    public async Task<TreeNodeDto<InfoTree>> UpdateNodeAsync(TreeNodeDto<InfoTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.InfoTrees
            .Include(c => c.Node)
            .FirstOrDefaultAsync(c => c.Id == nodeDto.Id, cancellationToken);
        if (entity == null)
            throw new KeyNotFoundException($"节点 {nodeDto.Id} 不存在");

        if (entity.Node != null)
            entity.Node.Name = nodeDto.Text ?? entity.Node.Name;
        entity.Description = nodeDto.Value?.Description;
        entity.SortOrder = nodeDto.SortOrder;
        entity.CanHaveChildren = nodeDto.CanHaveChildren;

        entity.ParentId = nodeDto.ParentId;

        dbContext.Update(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity.ToNodeDto(BuildText(entity));
    }

    public async Task<TreeNodeDto<InfoTree>> UpdateChildrenAsync(TreeNodeDto<InfoTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var entityChildren =
            await dbContext.InfoTrees.Where(x => x.ParentId == nodeDto.Id).ToListAsync(cancellationToken);

        foreach (var entity in entityChildren)
        {
            entity.SortOrder = nodeDto.Children?.FirstOrDefault(x => x.Id == entity.Id)?.SortOrder ?? 0;
        }

        dbContext.UpdateRange(entityChildren);

        await dbContext.SaveChangesAsync(cancellationToken);

        return nodeDto;
    }

    public async Task<bool> DeleteNodeAsync(string nodeId, CancellationToken cancellationToken = default)
    {
        var node = await dbContext.InfoTrees
            .FirstOrDefaultAsync(c => c.Id == nodeId, cancellationToken);

        if (node == null)
            return false;

        var hasChildren = await dbContext.InfoTrees
            .AnyAsync(c => c.ParentId == nodeId, cancellationToken);
        if (hasChildren)
            throw new InvalidOperationException("该节点仍有子节点，无法删除。请先删除全部子节点。");

        // 信息树不维护边，删除守卫不含边引用检查（与 SpaceTree 的差异点）。
        var hasEntities = await dbContext.InodeEntities
            .AnyAsync(m => m.InodeId == nodeId, cancellationToken);
        if (hasEntities)
            throw new InvalidOperationException("该节点仍有挂载的实体数据，无法删除。请先清空其全部实体数据。");

        dbContext.InfoTrees.Remove(node);

        var nodeRow = await dbContext.Nodes.FindAsync([nodeId], cancellationToken);
        if (nodeRow != null) dbContext.Nodes.Remove(nodeRow);

        await dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<bool> MoveNodeAsync(string nodeId, string? newParentId,
        CancellationToken cancellationToken = default)
    {
        var node = await dbContext.InfoTrees.FindAsync(new object[] { nodeId }, cancellationToken);
        if (node == null)
            throw new KeyNotFoundException($"节点 '{nodeId}' 不存在");

        if (await IsDescendantAsync(nodeId, newParentId, cancellationToken))
            return false;

        var oldParentId = node.ParentId;
        node.ParentId = newParentId;
        dbContext.Update(node);

        if (!string.IsNullOrEmpty(oldParentId))
        {
            var oldParentChildrenCount = await dbContext.InfoTrees
                .Where(c => c.ParentId == oldParentId)
                .CountAsync(cancellationToken);
            if (oldParentChildrenCount == 0)
            {
                var oldParent =
                    await dbContext.InfoTrees.FindAsync(new object[] { oldParentId }, cancellationToken);
                if (oldParent != null)
                {
                    oldParent.HasChildren = false;
                    dbContext.Update(oldParent);
                }
            }
        }

        if (!string.IsNullOrEmpty(newParentId))
        {
            var newParent = await dbContext.InfoTrees
                .Include(c => c.Node)
                .FirstOrDefaultAsync(c => c.Id == newParentId, cancellationToken);
            if (newParent is not null && !newParent.CanHaveChildren)
                throw new InvalidOperationException($"目标父节点「{newParent.Name}」不允许包含子节点");
            if (newParent != null)
            {
                newParent.HasChildren = true;
                dbContext.Update(newParent);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task<bool> IsDescendantAsync(string ancestorId, string? nodeId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(nodeId) || ancestorId == nodeId)
            return false;

        var sql = @"
            WITH RECURSIVE descendants AS (
                SELECT id FROM ""info_trees"" WHERE id = @ancestorId
                UNION ALL
                SELECT c.id FROM ""info_trees"" c
                INNER JOIN descendants d ON c.""parent_id"" = d.id
            )
            SELECT EXISTS (SELECT 1 FROM descendants WHERE id = @nodeId) AS ""Value""";

        var param1 = new NpgsqlParameter("@ancestorId", ancestorId);
        var param2 = new NpgsqlParameter("@nodeId", nodeId);
        var exists = await dbContext.Database
            .SqlQueryRaw<bool>(sql, param1, param2)
            .FirstOrDefaultAsync(cancellationToken);
        return exists;
    }

    public async Task<IReadOnlyList<string>> GetAncestorPathAsync(string nodeId,
        CancellationToken cancellationToken = default)
    {
        var path = new List<string>();
        var currentId = nodeId;

        while (!string.IsNullOrEmpty(currentId))
        {
            var node = await dbContext.InfoTrees
                .Where(c => c.Id == currentId)
                .Select(c => new { c.Id, c.ParentId })
                .FirstOrDefaultAsync(cancellationToken);

            if (node == null) break;

            path.Insert(0, node.Id);
            currentId = node.ParentId;
        }

        return path.AsReadOnly();
    }

    public async Task<IReadOnlyList<string>> GetAncestorPathAsyncAll(string nodeId,
        CancellationToken cancellationToken = default)
    {
        var path = new List<string>();
        var currentId = nodeId;

        while (!string.IsNullOrEmpty(currentId))
        {
            var node = await dbContext.InfoTrees
                .Where(c => c.Id == currentId)
                .Select(c => new { c.Id, c.ParentId })
                .FirstOrDefaultAsync(cancellationToken);

            if (node == null) break;

            path.Insert(0, node.Id);
            currentId = node.ParentId;
        }

        return path.AsReadOnly();
    }
}
