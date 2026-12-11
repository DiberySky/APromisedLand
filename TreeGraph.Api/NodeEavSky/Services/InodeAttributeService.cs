using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Api.NodeEavSky.Services;

public interface IInodeAttributeService
{
    /// <summary>列出某 iNode 下全部属性级引用（按 DisplayOrder 升序）。</summary>
    Task<IReadOnlyList<InodeAttribute>> ListAsync(
        string inodeId, CancellationToken ct = default);

    /// <summary>按 binding_id 取引用；inode 不匹配或不存在时返回 null。</summary>
    Task<InodeAttribute?> GetAsync(
        string inodeId, string bindingId, CancellationToken ct = default);

    /// <summary>新增一条引用（生成 binding_id 与私有 entity_id，排序取宿主级最大值 + 1）。</summary>
    Task<InodeAttribute> CreateAsync(
        string inodeId, string attributeId, string? nameOverride = null,
        CancellationToken ct = default);

    /// <summary>更新显示名覆盖；null / 空白表示恢复属性定义显示名。</summary>
    Task<bool> RenameAsync(
        string inodeId, string bindingId, string? nameOverride,
        CancellationToken ct = default);

    /// <summary>更新显示顺序（仅改排序值，不做连续性校验）。</summary>
    Task<bool> UpdateOrderAsync(
        string inodeId, string bindingId, int displayOrder,
        CancellationToken ct = default);

    /// <summary>删除引用行（属性值删除由 Facade 负责）。</summary>
    Task<bool> DeleteAsync(
        string inodeId, string bindingId, CancellationToken ct = default);

    /// <summary>某属性定义是否仍被任意宿主引用（删除守卫用）。</summary>
    Task<bool> ExistsByAttributeAsync(
        string attributeId, CancellationToken ct = default);

    /// <summary>宿主是否仍有属性级引用（宿主删除前的逻辑 RESTRICT 检查）。</summary>
    Task<bool> ExistsByInodeAsync(
        string inodeId, CancellationToken ct = default);
}

/// <summary>
/// iNode ↔ 属性级引用服务。
///
/// 只操作 inode_attribute，不触碰 EAV 表：属性值的读写仍走 EavWriteService。
/// </summary>
public class InodeAttributeService : IInodeAttributeService
{
    private readonly TreeGraphDbContext _db;

    public InodeAttributeService(TreeGraphDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<InodeAttribute>> ListAsync(
        string inodeId, CancellationToken ct = default)
    {
        return await _db.InodeAttributes
            .Where(x => x.InodeId == inodeId)
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.AttachedAt)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<InodeAttribute?> GetAsync(
        string inodeId, string bindingId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(bindingId)) return null;

        return await _db.InodeAttributes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
    }

    public async Task<InodeAttribute> CreateAsync(
        string inodeId, string attributeId, string? nameOverride = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(inodeId))
            throw new ArgumentException("inodeId 不能为空", nameof(inodeId));
        if (string.IsNullOrWhiteSpace(attributeId))
            throw new ArgumentException("attributeId 不能为空", nameof(attributeId));

        var exists = await _db.InodeAttributes.AnyAsync(
            x => x.InodeId == inodeId && x.AttributeId == attributeId, ct);
        if (exists)
            throw new InvalidOperationException("该节点已引用此属性，不能重复添加");

        var row = new InodeAttribute
        {
            BindingId = Guid.NewGuid().ToString("D"),
            InodeId = inodeId,
            AttributeId = attributeId,
            EntityId = Guid.NewGuid().ToString("D"),
            NameOverride = string.IsNullOrWhiteSpace(nameOverride)
                ? null : nameOverride.Trim(),
            DisplayOrder = await NextDisplayOrderAsync(inodeId, ct),
            AttachedAt = DateTimeOffset.UtcNow
        };

        _db.InodeAttributes.Add(row);
        await _db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<bool> RenameAsync(
        string inodeId, string bindingId, string? nameOverride,
        CancellationToken ct = default)
    {
        var row = await _db.InodeAttributes.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (row is null) return false;

        row.NameOverride = string.IsNullOrWhiteSpace(nameOverride)
            ? null : nameOverride.Trim();
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> UpdateOrderAsync(
        string inodeId, string bindingId, int displayOrder,
        CancellationToken ct = default)
    {
        var row = await _db.InodeAttributes.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (row is null) return false;

        row.DisplayOrder = displayOrder;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAsync(
        string inodeId, string bindingId, CancellationToken ct = default)
    {
        var row = await _db.InodeAttributes.FirstOrDefaultAsync(
            x => x.BindingId == bindingId && x.InodeId == inodeId, ct);
        if (row is null) return false;

        _db.InodeAttributes.Remove(row);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public Task<bool> ExistsByAttributeAsync(
        string attributeId, CancellationToken ct = default)
        => _db.InodeAttributes.AnyAsync(x => x.AttributeId == attributeId, ct);

    public Task<bool> ExistsByInodeAsync(
        string inodeId, CancellationToken ct = default)
        => _db.InodeAttributes.AnyAsync(x => x.InodeId == inodeId, ct);

    /// <summary>宿主级统一排序：类型绑定与变量引用共用同一序列，取两者最大值 + 1。</summary>
    private async Task<int> NextDisplayOrderAsync(
        string inodeId, CancellationToken ct)
    {
        var maxType = await _db.InodeEntities
            .Where(x => x.InodeId == inodeId)
            .MaxAsync(x => (int?)x.DisplayOrder, ct) ?? 0;
        var maxAttr = await _db.InodeAttributes
            .Where(x => x.InodeId == inodeId)
            .MaxAsync(x => (int?)x.DisplayOrder, ct) ?? 0;

        return Math.Max(maxType, maxAttr) + 1;
    }
}
