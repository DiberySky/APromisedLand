using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Api.NodeEavSky.Services;
using TreeGraph.Persistence.Data;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Controllers;

/// <summary>
/// 跨 iNode 查询。
/// </summary>
[ApiController]
[Route("api/inode")]
public class InodeQueryController : ControllerBase
{
    private readonly EavQueryService _query;
    private readonly IInodeEntityService _inodeEntities;
    private readonly EavReadService _read;
    private readonly TreeGraphDbContext _db;

    public InodeQueryController(
        EavQueryService query,
        IInodeEntityService inodeEntities,
        EavReadService read,
        TreeGraphDbContext db)
    {
        _query = query;
        _inodeEntities = inodeEntities;
        _read = read;
        _db = db;
    }

    /// <summary>
    /// 跨 iNode 查询（可选限定 inodeId）。
    /// 请求体：
    /// {
    ///   "inodeId": "可选",
    ///   "entityType": "CategoryTree",     // 类型名
    ///   "filters": [...],
    ///   "orderByAttribute": "可选",
    ///   "orderDescending": false,
    ///   "page": 1,
    ///   "pageSize": 20
    /// }
    /// </summary>
    [HttpPost("query")]
    public async Task<IActionResult> Query(
        [FromBody] InodeQueryRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.EntityType))
            return BadRequest(new { error = "entityType 必填" });

        // 1. 确定候选 entity_id 集合
        IReadOnlyCollection<string>? allowedEntityIds = null;

        var isStandalone = string.Equals(
            request.EntityType, StandaloneAttributes.EntityType, StringComparison.Ordinal);

        var kind = await _db.EntityTypes
            .Where(t => t.EntityType == request.EntityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct) ?? EntityTypeKinds.Manual;

        // 变量查询：按属性内部名限定到单个独立属性
        string? standaloneAttributeId = null;
        if (isStandalone && !string.IsNullOrWhiteSpace(request.AttributeName))
        {
            standaloneAttributeId = await _db.AttributeCatalog
                .Where(a => a.EntityType == StandaloneAttributes.EntityType
                            && a.AttributeName == request.AttributeName)
                .Select(a => a.AttributeId)
                .FirstOrDefaultAsync(ct);

            if (standaloneAttributeId is null)
            {
                return Ok(new PagedResult<InodeEntityDto>
                {
                    Items = new List<InodeEntityDto>(),
                    Total = 0,
                    Page = request.Page,
                    PageSize = request.PageSize
                });
            }
        }

        if (!string.IsNullOrEmpty(request.InodeId) || standaloneAttributeId is not null)
        {
            var ids = new List<string>();

            if (isStandalone)
            {
                var attrQuery = _db.InodeAttributes.AsQueryable();
                if (!string.IsNullOrEmpty(request.InodeId))
                    attrQuery = attrQuery.Where(a => a.InodeId == request.InodeId);
                if (standaloneAttributeId is not null)
                    attrQuery = attrQuery.Where(a => a.AttributeId == standaloneAttributeId);

                ids.AddRange(await attrQuery.Select(a => a.EntityId).ToListAsync(ct));
            }
            else if (!string.IsNullOrEmpty(request.InodeId))
            {
                var bindings = await _inodeEntities.ListBindingsAsync(
                    request.InodeId, request.EntityType, ct);
                ids.AddRange(bindings.Select(m => m.EntityId));

                // 表格：候选 = 表实例 + 其下全部行实体
                if (kind == EntityTypeKinds.Table && ids.Count > 0)
                {
                    var rowIds = await _db.TableRows
                        .Where(r => ids.Contains(r.TableEntityId))
                        .Select(r => r.RowEntityId)
                        .ToListAsync(ct);
                    ids.AddRange(rowIds);
                }
            }

            allowedEntityIds = ids;

            if (allowedEntityIds.Count == 0)
            {
                return Ok(new PagedResult<InodeEntityDto>
                {
                    Items = new List<InodeEntityDto>(),
                    Total = 0,
                    Page = request.Page,
                    PageSize = request.PageSize
                });
            }
        }

        // 2. 走查询
        var internalReq = new Shared.NodeEavSky.Dtos.EavQueryRequest
        {
            EntityType = request.EntityType,
            Filters = request.Filters,
            OrderByAttribute = request.OrderByAttribute,
            OrderDescending = request.OrderDescending,
            Page = request.Page,
            PageSize = request.PageSize
        };

        try
        {
            var result = await _query.QueryWithAllowedIdsAsync(
                request.EntityType, allowedEntityIds, internalReq, ct);

            // 3. 反查 inode_id（若跨 iNode 查询，需要给每个结果填充）
            var entityIds = result.Items.Select(e => e.EntityId).ToList();
            var inodeMap = await BuildInodeMapAsync(
                entityIds, request.EntityType, request.InodeId, kind, ct);

            var dto = new PagedResult<InodeEntityDto>
            {
                Items = result.Items.Select(e => new InodeEntityDto(
                    inodeMap.GetValueOrDefault(e.EntityId, ""),
                    e.EntityId,
                    e.EntityType,
                    ToJsonDict(e),
                    e.UpdatedAt)).ToList(),
                Total = result.Total,
                Page = result.Page,
                PageSize = result.PageSize
            };

            return Ok(dto);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (NotSupportedException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    // ============================================================
    // 辅助
    // ============================================================

    private async Task<Dictionary<string, string>> BuildInodeMapAsync(
        IEnumerable<string> entityIds, string entityType,
        string? inodeId, string kind, CancellationToken ct)
    {
        var map = new Dictionary<string, string>();
        var wanted = entityIds.ToHashSet(StringComparer.Ordinal);

        // 已指定 inodeId 时无需反查
        if (!string.IsNullOrEmpty(inodeId))
        {
            foreach (var id in wanted)
                map[id] = inodeId;
            return map;
        }

        // 变量引用：entityId → 唯一宿主
        if (string.Equals(entityType, StandaloneAttributes.EntityType, StringComparison.Ordinal))
        {
            var attrRows = await _db.InodeAttributes
                .Where(a => wanted.Contains(a.EntityId))
                .Select(a => new { a.EntityId, a.InodeId })
                .AsNoTracking()
                .ToListAsync(ct);

            foreach (var row in attrRows)
                map[row.EntityId] = row.InodeId;

            return map;
        }

        // 跨 iNode：一条 EAV 数据只属于一条绑定，因此 entityId → 唯一宿主
        var bindings = await _inodeEntities.ListByTypeAsync(entityType, ct);
        var hostByEntity = bindings
            .GroupBy(b => b.EntityId)
            .ToDictionary(g => g.Key, g => g.First().InodeId);

        foreach (var id in wanted)
            map[id] = hostByEntity.GetValueOrDefault(id, "");

        // 表格行：行实体挂在表实例下，宿主取表实例的宿主
        if (kind == EntityTypeKinds.Table)
        {
            var tableIds = hostByEntity.Keys.ToList();
            if (tableIds.Count > 0)
            {
                var rows = await _db.TableRows
                    .Where(r => tableIds.Contains(r.TableEntityId))
                    .Select(r => new { r.RowEntityId, r.TableEntityId })
                    .ToListAsync(ct);

                foreach (var row in rows)
                {
                    if (wanted.Contains(row.RowEntityId))
                        map[row.RowEntityId] = hostByEntity[row.TableEntityId];
                }
            }
        }

        return map;
    }

    private static Dictionary<string, JsonElement> ToJsonDict(
        DynamicEntity e)
    {
        var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var dict = new Dictionary<string, JsonElement>();
        foreach (var (k, v) in e.Properties)
        {
            dict[k] = v is null
                ? JsonDocument.Parse("null").RootElement.Clone()
                : JsonSerializer.SerializeToElement(v, v.GetType(), opts);
        }
        return dict;
    }
}
