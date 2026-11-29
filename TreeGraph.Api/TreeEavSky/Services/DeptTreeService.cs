using TreeGraph.Persistence.Data;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky;
using TreeGraph.Shared.TreeEavSky.Entities;
using TreeGraph.Shared.TreeEavSky.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TreeGraph.Api.TreeEavSky.Services;

/// <summary>
/// 部门树服务（表 dept_trees）。
///
/// 部门树是与空间无关的独立固定树：不写 parent_of 派生边、不发布 InodeChangedEvent，
/// 因此不会进入图同步与语义搜索（符合「仅武汉供电段空间同步到图」的阶段目标）。
/// 设备等实体通过 EAV 属性（Dept.deptId）引用部门节点 Id，删除时做引用守卫。
/// </summary>
public class DeptTreeService(TreeGraphDbContext dbContext) : ITreeService<DeptTree>
{
    private static string BuildText(DeptTree c) => c.Name ?? string.Empty;

    public async Task<IReadOnlyList<TreeNodeDto<DeptTree>>> GetRootNodesAsync(string? rootId = null,
        CancellationToken cancellationToken = default)
    {
        List<TreeNodeDto<DeptTree>> roots = [];

        if (rootId != null)
        {
            var rootItem = await dbContext.DeptTrees
                .Include(c => c.Node)
                .FirstAsync(c => c.Id == rootId, cancellationToken);

            roots.Add(rootItem.ToNodeDto(BuildText(rootItem)));
        }
        else
        {
            var items = await dbContext.DeptTrees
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

    public async Task<IReadOnlyList<TreeNodeDto<DeptTree>>> GetChildrenAsync(string parentId,
        CancellationToken cancellationToken = default)
    {
        var childrenItems = await dbContext.DeptTrees
            .Include(c => c.Node)
            .Where(c => c.ParentId == parentId)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);
        var children = childrenItems.Select(c => c.ToNodeDto(BuildText(c))).ToList();

        foreach (var child in children)
        {
            var parent = await dbContext.DeptTrees
                .Include(c => c.Node)
                .FirstAsync(c => c.Id == parentId, cancellationToken);

            child.Parent = parent;
            child.Value!.Parent = parent;

            var grandsonItems = await dbContext.DeptTrees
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
    public async Task<TreeNodeDto<DeptTree>?> GetNodeByIdAsync(string id,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.DeptTrees
            .Include(c => c.Node)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity == null) return null;

        var dto = entity.ToNodeDto(BuildText(entity));
        dto.HasChildren = await dbContext.DeptTrees
            .AnyAsync(c => c.ParentId == id, cancellationToken);

        if (!string.IsNullOrEmpty(entity.ParentId))
        {
            var parent = await dbContext.DeptTrees
                .Include(c => c.Node)
                .FirstOrDefaultAsync(c => c.Id == entity.ParentId, cancellationToken);
            dto.Parent = parent;
            if (dto.Value != null) dto.Value.Parent = parent;
        }

        return dto;
    }

    public async Task<IReadOnlyList<TreeNodeDto<DeptTree>>> QueryNodesAsync(TreeQueryParams queryParams,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.DeptTrees.Include(c => c.Node).AsQueryable();

        if (!string.IsNullOrEmpty(queryParams.ParentId))
            query = query.Where(c => c.ParentId == queryParams.ParentId);
        else if (queryParams.ParentId == null)
            query = query.Where(c => c.ParentId == null);

        if (!string.IsNullOrEmpty(queryParams.SearchTerm))
            query = query.Where(c => c.Node!.Name.Contains(queryParams.SearchTerm));

        if (queryParams.OnlyWithChildren)
            query = query.Where(c => c.HasChildren);

        var items = await query
            .OrderBy(c => c.SortOrder)
            .Skip((queryParams.Page - 1) * queryParams.PageSize)
            .Take(queryParams.PageSize)
            .ToListAsync(cancellationToken);
        return items.Select(c => c.ToNodeDto(BuildText(c))).ToList();
    }

    public async Task<TreeNodeDto<DeptTree>?> GetFullTreeAsync(string? rootId = null,
        CancellationToken cancellationToken = default)
    {
        var allNodes = await dbContext.DeptTrees
            .Include(c => c.Node)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(cancellationToken);
        if (allNodes.Count == 0)
            return null;

        DeptTree? rootEntity;
        if (string.IsNullOrEmpty(rootId))
        {
            rootEntity = allNodes.FirstOrDefault(n => n.ParentId == null);
            if (rootEntity == null)
                return null;
        }
        else
        {
            rootEntity = allNodes.FirstOrDefault(n => n.Id == rootId);
            if (rootEntity == null)
                return null;
        }

        return rootEntity.ToNodeDto(BuildText(rootEntity));
    }

    public async Task<TreeNodeDto<DeptTree>> CreateNodeAsync(TreeNodeDto<DeptTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var id = string.IsNullOrEmpty(nodeDto.Id) ? Guid.NewGuid().ToString() : nodeDto.Id;
        var name = nodeDto.Text ?? string.Empty;

        var entity = new DeptTree
        {
            Id = id,
            ParentId = nodeDto.ParentId,
            SortOrder = nodeDto.SortOrder,
            CanHaveChildren = nodeDto.CanHaveChildren,
            HasChildren = false
        };

        if (!string.IsNullOrEmpty(entity.ParentId))
        {
            var parent = await dbContext.DeptTrees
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
            HostType = "DeptTree",
            Name = name,
        });
        await dbContext.DeptTrees.AddAsync(entity, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity.ToNodeDto(name);
    }

    public async Task<TreeNodeDto<DeptTree>> UpdateNodeAsync(TreeNodeDto<DeptTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.DeptTrees
            .Include(c => c.Node)
            .FirstOrDefaultAsync(c => c.Id == nodeDto.Id, cancellationToken);
        if (entity == null)
            throw new KeyNotFoundException($"节点 {nodeDto.Id} 不存在");

        if (entity.Node != null)
            entity.Node.Name = nodeDto.Text ?? entity.Node.Name;
        entity.SortOrder = nodeDto.SortOrder;
        entity.CanHaveChildren = nodeDto.CanHaveChildren;

        entity.ParentId = nodeDto.ParentId;

        dbContext.Update(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity.ToNodeDto(BuildText(entity));
    }

    public async Task<TreeNodeDto<DeptTree>> UpdateChildrenAsync(TreeNodeDto<DeptTree> nodeDto,
        CancellationToken cancellationToken = default)
    {
        var entityChildren =
            await dbContext.DeptTrees.Where(x => x.ParentId == nodeDto.Id).ToListAsync(cancellationToken);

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
        var node = await dbContext.DeptTrees
            .FirstOrDefaultAsync(c => c.Id == nodeId, cancellationToken);

        if (node == null)
            return false;

        // 守卫 1：仍有子部门，拒绝删除
        var hasChildren = await dbContext.DeptTrees
            .AnyAsync(c => c.ParentId == nodeId, cancellationToken);
        if (hasChildren)
            throw new InvalidOperationException("该部门仍有子部门，无法删除。请先删除全部子部门。");

        // 守卫 2：仍被 EAV 属性引用（Dept.deptId = 本节点 Id），拒绝删除
        var deptIdAttributeIds = await dbContext.AttributeCatalog
            .Where(a => a.EntityType == "Dept" && a.AttributeName == "deptId")
            .Select(a => a.AttributeId)
            .ToListAsync(cancellationToken);
        if (deptIdAttributeIds.Count > 0)
        {
            var isReferenced = await dbContext.AttributeValues
                .AnyAsync(v => deptIdAttributeIds.Contains(v.AttributeId) && v.ValueString == nodeId,
                    cancellationToken);
            if (isReferenced)
                throw new InvalidOperationException("该部门仍被实体引用，无法删除。请先解除引用该部门的实体。");
        }

        // 守卫 3：仍有挂载的实体数据，拒绝删除
        var hasEntities = await dbContext.InodeEntities
            .AnyAsync(m => m.InodeId == nodeId, cancellationToken);
        if (hasEntities)
            throw new InvalidOperationException("该部门仍有挂载的实体数据，无法删除。请先清空其全部实体数据。");

        var declarations = await dbContext.InodeEntityTypes
            .Where(x => x.InodeId == nodeId)
            .ToListAsync(cancellationToken);
        dbContext.InodeEntityTypes.RemoveRange(declarations);

        dbContext.DeptTrees.Remove(node);

        var nodeRow = await dbContext.Nodes.FindAsync([nodeId], cancellationToken);
        if (nodeRow != null) dbContext.Nodes.Remove(nodeRow);

        await dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<bool> MoveNodeAsync(string nodeId, string? newParentId,
        CancellationToken cancellationToken = default)
    {
        var node = await dbContext.DeptTrees.FindAsync(new object[] { nodeId }, cancellationToken);
        if (node == null)
            throw new KeyNotFoundException($"节点 '{nodeId}' 不存在");

        if (await IsDescendantAsync(nodeId, newParentId, cancellationToken))
            return false;

        var oldParentId = node.ParentId;
        node.ParentId = newParentId;
        dbContext.Update(node);

        if (!string.IsNullOrEmpty(oldParentId))
        {
            var oldParentChildrenCount = await dbContext.DeptTrees
                .Where(c => c.ParentId == oldParentId)
                .CountAsync(cancellationToken);
            if (oldParentChildrenCount == 0)
            {
                var oldParent =
                    await dbContext.DeptTrees.FindAsync(new object[] { oldParentId }, cancellationToken);
                if (oldParent != null)
                {
                    oldParent.HasChildren = false;
                    dbContext.Update(oldParent);
                }
            }
        }

        if (!string.IsNullOrEmpty(newParentId))
        {
            var newParent = await dbContext.DeptTrees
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

    private async Task<bool> IsDescendantAsync(string ancestorId, string? nodeId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(nodeId) || ancestorId == nodeId)
            return false;

        var sql = @"
            WITH RECURSIVE descendants AS (
                SELECT id FROM ""dept_trees"" WHERE id = @ancestorId
                UNION ALL
                SELECT c.id FROM ""dept_trees"" c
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
            var node = await dbContext.DeptTrees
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
