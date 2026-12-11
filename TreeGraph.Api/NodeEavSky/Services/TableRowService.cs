using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Shared.NodeEavSky;

namespace TreeGraph.Api.NodeEavSky.Services;

public interface ITableRowService
{
    /// <summary>列出表实例下的全部行（按显示顺序）。</summary>
    Task<IReadOnlyList<TableRow>> ListAsync(
        string tableEntityId, CancellationToken ct = default);

    /// <summary>新建空行（属性值由调用方随后写入）。</summary>
    Task<TableRow> CreateAsync(
        string tableEntityId, string changedBy, string? correlationId = null,
        CancellationToken ct = default);

    /// <summary>删除行及其属性值；行作为宿主仍有绑定时拒绝。</summary>
    Task<bool> DeleteAsync(
        string tableEntityId, string rowEntityId,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default);

    /// <summary>更新行显示顺序。</summary>
    Task<bool> UpdateOrderAsync(
        string tableEntityId, string rowEntityId, int displayOrder,
        CancellationToken ct = default);

    /// <summary>表实例下的行数。</summary>
    Task<int> CountAsync(string tableEntityId, CancellationToken ct = default);

    /// <summary>表实例下是否存在行。</summary>
    Task<bool> AnyForTableAsync(string tableEntityId, CancellationToken ct = default);

    /// <summary>表实例对应的实体类型名（行的属性列来源）。</summary>
    Task<string> GetEntityTypeAsync(string tableEntityId, CancellationToken ct = default);
}

/// <summary>
/// 表格行服务：行存放在 table_row，属性值仍走 attribute_values
/// （entity_id = row_entity_id）。EAV 不校验宿主存在性，只校验表实例结构。
/// </summary>
public class TableRowService : ITableRowService
{
    private readonly TreeGraphDbContext _db;
    private readonly EavWriteService _write;

    public TableRowService(TreeGraphDbContext db, EavWriteService write)
    {
        _db = db;
        _write = write;
    }

    public async Task<IReadOnlyList<TableRow>> ListAsync(
        string tableEntityId, CancellationToken ct = default)
    {
        return await _db.TableRows
            .Where(x => x.TableEntityId == tableEntityId)
            .OrderBy(x => x.DisplayOrder)
            .ThenBy(x => x.CreatedAt)
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task<TableRow> CreateAsync(
        string tableEntityId, string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        await RequireTableInstanceAsync(tableEntityId, ct);

        var displayOrder = await _db.TableRows
            .Where(x => x.TableEntityId == tableEntityId)
            .MaxAsync(x => (int?)x.DisplayOrder, ct) + 1 ?? 1;

        var row = new TableRow
        {
            RowEntityId = Guid.NewGuid().ToString("D"),
            TableEntityId = tableEntityId,
            DisplayOrder = displayOrder,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.TableRows.Add(row);
        await _db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<bool> DeleteAsync(
        string tableEntityId, string rowEntityId,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        var table = await RequireTableInstanceAsync(tableEntityId, ct);

        var row = await _db.TableRows.FirstOrDefaultAsync(
            x => x.RowEntityId == rowEntityId && x.TableEntityId == tableEntityId, ct);
        if (row is null) return false;

        // 行作为宿主仍有绑定时拒绝删除（逻辑 RESTRICT，不级联）
        var isHost = await _db.InodeEntities.AnyAsync(x => x.InodeId == rowEntityId, ct)
                     || await _db.InodeAttributes.AnyAsync(x => x.InodeId == rowEntityId, ct);
        if (isHost)
            throw new InvalidOperationException(
                "该行仍作为宿主挂载了属性绑定，无法删除。请先删除其绑定。");

        await _write.DeleteEntityAsync(
            rowEntityId, table.EntityType, changedBy, correlationId, ct);

        _db.TableRows.Remove(row);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> UpdateOrderAsync(
        string tableEntityId, string rowEntityId, int displayOrder,
        CancellationToken ct = default)
    {
        var row = await _db.TableRows.FirstOrDefaultAsync(
            x => x.RowEntityId == rowEntityId && x.TableEntityId == tableEntityId, ct);
        if (row is null) return false;

        row.DisplayOrder = displayOrder;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public Task<int> CountAsync(string tableEntityId, CancellationToken ct = default)
        => _db.TableRows.CountAsync(x => x.TableEntityId == tableEntityId, ct);

    public Task<bool> AnyForTableAsync(string tableEntityId, CancellationToken ct = default)
        => _db.TableRows.AnyAsync(x => x.TableEntityId == tableEntityId, ct);

    public async Task<string> GetEntityTypeAsync(
        string tableEntityId, CancellationToken ct = default)
        => (await RequireTableInstanceAsync(tableEntityId, ct)).EntityType;

    /// <summary>校验 tableEntityId 是真实存在的表实例绑定。</summary>
    private async Task<InodeEntity> RequireTableInstanceAsync(
        string tableEntityId, CancellationToken ct)
    {
        var binding = await _db.InodeEntities.AsNoTracking()
            .FirstOrDefaultAsync(x => x.EntityId == tableEntityId, ct)
            ?? throw new InvalidOperationException($"表实例 {tableEntityId} 不存在");

        var kind = await _db.EntityTypes
            .Where(t => t.EntityType == binding.EntityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct);
        if (kind != EntityTypeKinds.Table)
            throw new InvalidOperationException(
                $"实体 {tableEntityId} 不是表格实例（类型 {binding.EntityType} 不是表格）");

        return binding;
    }
}