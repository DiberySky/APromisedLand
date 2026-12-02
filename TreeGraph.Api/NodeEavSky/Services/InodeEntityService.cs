using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Shared.NodeEavSky;

namespace TreeGraph.Api.NodeEavSky.Services;

public interface IInodeEntityService
{
    // ============================================================
    // 绑定层（一条绑定 = 一个名字 + 一条私有 EAV 数据）
    // ============================================================

    /// <summary>列出某 iNode 下的全部命名绑定。</summary>
    Task<IReadOnlyList<InodeEntity>> ListBindingsAsync(
        string inodeId, CancellationToken ct = default);

    /// <summary>列出某 iNode 在某类型下的全部命名绑定。</summary>
    Task<IReadOnlyList<InodeEntity>> ListBindingsAsync(
        string inodeId, string entityType, CancellationToken ct = default);

    /// <summary>按 binding_id 取绑定；inode 不匹配或不存在时返回 null。</summary>
    Task<InodeEntity?> GetBindingAsync(
        string inodeId, string bindingId, CancellationToken ct = default);

    /// <summary>新建命名绑定（生成 binding_id 与该绑定私有的 entity_id）。</summary>
    Task<(string BindingId, string EntityId)> CreateBindingAsync(
        string inodeId, string entityType, string name, CancellationToken ct = default);

    /// <summary>重命名绑定；名字在该 (inode, type) 下必须唯一。</summary>
    Task<bool> RenameBindingAsync(
        string inodeId, string bindingId, string newName, CancellationToken ct = default);

    /// <summary>更新绑定显示顺序（仅改排序值，不做连续性校验）。</summary>
    Task<bool> UpdateBindingOrderAsync(
        string inodeId, string bindingId, int displayOrder, CancellationToken ct = default);

    /// <summary>删除绑定行（EAV 数据的删除由 Facade 负责）。</summary>
    Task<bool> DeleteBindingAsync(
        string inodeId, string bindingId, CancellationToken ct = default);

    /// <summary>列出某类型名下所有绑定（跨 iNode 查询限定候选集用）。</summary>
    Task<IReadOnlyList<InodeEntity>> ListByTypeAsync(
        string entityType, CancellationToken ct = default);

    /// <summary>
    /// 宿主是否仍有 EAV 绑定引用（宿主删除前的逻辑 RESTRICT 检查）。
    /// 宿主 → EAV 单向依赖，EAV 不反向依赖任何宿主领域。
    /// </summary>
    Task<bool> ExistsBindingsByHostAsync(
        string hostId, CancellationToken ct = default);

    // ============================================================
    // 声明层
    // ============================================================

    Task<IReadOnlyList<InodeEntityType>> ListDeclarationsAsync(
        string inodeId, CancellationToken ct = default);

    Task AttachAsync(
        string inodeId, string entityType, CancellationToken ct = default);

    Task<bool> DetachAsync(
        string inodeId, string entityType, CancellationToken ct = default);
}

/// <summary>
/// iNode ↔ 实体绑定服务。
///
/// 不触碰任何 EAV 表，只操作 inode_entitytype / inode_entity。
/// inode_entity 为「命名绑定」表：每条绑定拥有独立名字与独立 entity_id，
/// 因此同一 iNode 同一类型可建多条绑定，绑定之间数据互不共享。
/// </summary>
public class InodeEntityService : IInodeEntityService
{
    private readonly TreeGraphDbContext _db;

    public InodeEntityService(TreeGraphDbContext db)
    {
        _db = db;
    }

    // ============================================================
    // 绑定层
    // ============================================================

    public async Task<IReadOnlyList<InodeEntity>> ListBindingsAsync(
        string inodeId, CancellationToken ct = default)
    {
        return await _db.InodeEntities
            .Where(x => x.InodeId == inodeId)
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.AttachedAt)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InodeEntity>> ListBindingsAsync(
        string inodeId, string entityType, CancellationToken ct = default)
    {
        return await _db.InodeEntities
            .Where(x => x.InodeId == inodeId && x.EntityType == entityType)
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.AttachedAt)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<InodeEntity?> GetBindingAsync(
        string inodeId, string bindingId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(bindingId)) return null;

        return await _db.InodeEntities
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
    }

    public async Task<(string BindingId, string EntityId)> CreateBindingAsync(
        string inodeId, string entityType, string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(inodeId))
            throw new ArgumentException("inodeId 不能为空", nameof(inodeId));
        if (string.IsNullOrWhiteSpace(entityType))
            throw new ArgumentException("entityType 不能为空", nameof(entityType));

        var typeDef = await _db.EntityTypes.AsNoTracking()
            .FirstOrDefaultAsync(t => t.EntityType == entityType, ct);
        var kind = typeDef?.Kind ?? EntityTypeKinds.Manual;

        // 同宿主同类型先 1:1：表格的「多行」由 table_row 表达，不再是多条绑定
        var existingNames = await _db.InodeEntities
            .Where(x => x.InodeId == inodeId && x.EntityType == entityType)
            .Select(x => x.Name)
            .ToListAsync(ct);

        if (existingNames.Count > 0)
            throw new InvalidOperationException(
                kind == EntityTypeKinds.Table
                    ? $"节点上已存在类型「{entityType}」的表实例，一个节点只能有一张该表"
                    : $"节点上已存在类型「{entityType}」的实例，该类型只能有一份");

        string trimmed;
        if (kind == EntityTypeKinds.Table)
        {
            // 表实例名自动取类型显示名
            trimmed = typeDef?.DisplayName is { Length: > 0 } dn ? dn : entityType;
        }
        else if (string.IsNullOrWhiteSpace(name))
        {
            trimmed = typeDef?.DisplayName is { Length: > 0 } dn ? dn : entityType;
        }
        else
        {
            trimmed = name.Trim();
        }

        var now = DateTimeOffset.UtcNow;
        var bindingId = Guid.NewGuid().ToString("D");
        var entityId = Guid.NewGuid().ToString("D");

        // 显示顺序：现有条目数 + 1（与属性定义新建规则一致）
        var displayOrder = await _db.InodeEntities
            .Where(x => x.InodeId == inodeId)
            .MaxAsync(x => (int?)x.DisplayOrder, ct) + 1 ?? 1;

        _db.InodeEntities.Add(new InodeEntity
        {
            BindingId = bindingId,
            Name = trimmed,
            InodeId = inodeId,
            EntityType = entityType,
            EntityId = entityId,
            DisplayOrder = displayOrder,
            AttachedAt = now
        });

        await EnsureDeclarationAsync(inodeId, entityType, now, ct);
        await _db.SaveChangesAsync(ct);
        return (bindingId, entityId);
    }

    public async Task<bool> RenameBindingAsync(
        string inodeId, string bindingId, string newName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(newName))
            throw new ArgumentException("绑定名不能为空", nameof(newName));

        var trimmed = newName.Trim();

        var binding = await _db.InodeEntities.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (binding is null) return false;

        var kind = await _db.EntityTypes
            .Where(t => t.EntityType == binding.EntityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct);
        if (kind == EntityTypeKinds.Table)
            throw new InvalidOperationException(
                "表实例名称自动取类型显示名，不可重命名");

        if (binding.Name == trimmed) return true;

        var duplicated = await _db.InodeEntities.AnyAsync(
            x => x.InodeId == inodeId
                 && x.EntityType == binding.EntityType
                 && x.Name == trimmed
                 && x.BindingId != bindingId, ct);
        if (duplicated)
            throw new InvalidOperationException(
                $"类型「{binding.EntityType}」下已存在名为「{trimmed}」的绑定，请换一个名称");

        binding.Name = trimmed;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> UpdateBindingOrderAsync(
        string inodeId, string bindingId, int displayOrder, CancellationToken ct = default)
    {
        var binding = await _db.InodeEntities.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (binding is null) return false;

        binding.DisplayOrder = displayOrder;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteBindingAsync(
        string inodeId, string bindingId, CancellationToken ct = default)
    {
        var binding = await _db.InodeEntities.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (binding is null) return false;

        // 表实例仍有行时拒绝删除（逻辑 RESTRICT，不级联）
        var kind = await _db.EntityTypes
            .Where(t => t.EntityType == binding.EntityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct);
        if (kind == EntityTypeKinds.Table)
        {
            var hasRows = await _db.TableRows
                .AnyAsync(x => x.TableEntityId == binding.EntityId, ct);
            if (hasRows)
                throw new InvalidOperationException(
                    "该表实例仍有行数据，无法删除。请先删除全部行。");
        }

        _db.InodeEntities.Remove(binding);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<InodeEntity>> ListByTypeAsync(
        string entityType, CancellationToken ct = default)
    {
        return await _db.InodeEntities
            .Where(x => x.EntityType == entityType)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public Task<bool> ExistsBindingsByHostAsync(
        string hostId, CancellationToken ct = default)
        => _db.InodeEntities.AnyAsync(x => x.InodeId == hostId, ct);

    // ============================================================
    // 声明层
    // ============================================================

    public async Task<IReadOnlyList<InodeEntityType>> ListDeclarationsAsync(
        string inodeId, CancellationToken ct = default)
    {
        return await _db.InodeEntityTypes
            .Where(x => x.InodeId == inodeId)
            .OrderBy(x => x.EntityType)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task AttachAsync(
        string inodeId, string entityType, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(inodeId))
            throw new ArgumentException("inodeId 不能为空", nameof(inodeId));
        if (string.IsNullOrWhiteSpace(entityType))
            throw new ArgumentException("entityType 不能为空", nameof(entityType));

        // 幂等
        var exists = await _db.InodeEntityTypes
            .AnyAsync(x => x.InodeId == inodeId && x.EntityType == entityType, ct);
        if (exists) return;

        _db.InodeEntityTypes.Add(new InodeEntityType
        {
            InodeId = inodeId,
            EntityType = entityType,
            AttachedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<bool> DetachAsync(
        string inodeId, string entityType, CancellationToken ct = default)
    {
        // 仍有绑定存在时拒绝，避免留下悬空绑定
        var hasBinding = await _db.InodeEntities
            .AnyAsync(x => x.InodeId == inodeId && x.EntityType == entityType, ct);
        if (hasBinding)
            throw new InvalidOperationException(
                "该 iNode 下仍存在该类型的绑定，请先删除全部绑定后再取消声明");

        var link = await _db.InodeEntityTypes
            .FirstOrDefaultAsync(
                x => x.InodeId == inodeId && x.EntityType == entityType, ct);
        if (link is null) return false;

        _db.InodeEntityTypes.Remove(link);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>绑定存在时必须同时存在类型声明（混合模式：自动补声明）。</summary>
    private async Task EnsureDeclarationAsync(
        string inodeId, string entityType, DateTimeOffset now, CancellationToken ct)
    {
        var declared = await _db.InodeEntityTypes.AnyAsync(
            x => x.InodeId == inodeId && x.EntityType == entityType, ct);
        if (declared) return;

        _db.InodeEntityTypes.Add(new InodeEntityType
        {
            InodeId = inodeId,
            EntityType = entityType,
            AttachedAt = now
        });
    }
}
