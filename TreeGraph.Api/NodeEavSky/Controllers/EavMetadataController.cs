using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Api.NodeEavSky.Services;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Controllers;

/// <summary>
/// EAV 元数据端点（属性定义）。
///
/// ★ 实体类型是唯一容器：表格列 / 组合字段就是所属实体类型的属性，
///   因此这里只维护 attribute_catalog，不再有表格/组合定义端点。
/// </summary>
[ApiController]
[Route("api/eav/metadata")]
public class EavMetadataController : ControllerBase
{
    private readonly TreeGraphDbContext _db;
    private readonly IAttributeCache _attrCache;

    public EavMetadataController(TreeGraphDbContext db, IAttributeCache attrCache)
    {
        _db = db;
        _attrCache = attrCache;
    }

    // ============================================================
    // 属性定义
    // ============================================================

    /// <summary>
    /// 创建属性定义（也是表格列 / 组合字段的创建入口）。
    ///
    /// AttributeName 可选：
    ///   - null / 空：自动生成 `attr_` + 12 位 hex
    ///   - 非空：必须字母开头，字母/数字/下划线，且同一 EntityType 下唯一
    /// </summary>
    [HttpPost("attributes")]
    public async Task<IActionResult> CreateAttribute(
        [FromBody] CreateAttributeRequest req, CancellationToken ct)
    {
        // ---- 基础校验 ----
        if (string.IsNullOrWhiteSpace(req.EntityType))
            return BadRequest(new { error = "EntityType 必填" });
        if (string.IsNullOrWhiteSpace(req.DisplayName))
            return BadRequest(new { error = "DisplayName 必填" });
        if (!EavDataTypes.All.Contains(req.DataType))
            return BadRequest(new { error = $"未知的 dataType: {req.DataType}" });

        // ---- 实体类型登记 ----
        // 用户自建类型须已登记在 entity_type_catalog；内置宿主类型（四棵树 + 通用节点）免登记。
        var entityTypeDef = await _db.EntityTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.EntityType == req.EntityType, ct);
        if (entityTypeDef is null && !HostTypeCatalog.Contains(req.EntityType))
            return BadRequest(new
            {
                error = $"实体类型不存在: {req.EntityType}。请先在「实体类型管理」中创建"
            });

        // ---- 引用匹配（只有 single_choice 可以引用选项集）----
        if (req.DataType == EavDataTypes.SingleChoice)
        {
            if (req.RefOptionSetId is { } sid
                && !await _db.OptionSets.AnyAsync(s => s.OptionSetId == sid, ct))
                return BadRequest(new { error = $"选项集不存在: {sid}" });
        }
        else if (req.RefOptionSetId is not null)
        {
            return BadRequest(new { error = "只有 single_choice 类型可以引用选项集" });
        }

        // ---- property_tree 禁挂树节点（避免「树节点的属性又是一棵树」套娃） ----
        if (req.DataType == EavDataTypes.PropertyTree
            && HostTypeCatalog.IsTreeHost(req.EntityType))
            return BadRequest(new { error = "属性树（property_tree）不能应用到树节点" });

        // ---- 时序表：时间维度列锁定（前 N 列）----
        if (entityTypeDef is { IsRecordTable: true })
        {
            var lockedCount = entityTypeDef.HasTimeColumn ? 2 : 1;
            if (req.DisplayOrder < lockedCount)
                return BadRequest(new
                {
                    error = $"时序记录表前 {lockedCount} 列为时间维度列（锁定），新列显示顺序须 ≥ {lockedCount}"
                });
        }

        // ---- AttributeName 生成 / 校验 ----
        string attributeName;
        bool userSpecified = !string.IsNullOrWhiteSpace(req.AttributeName);

        if (userSpecified)
        {
            attributeName = req.AttributeName!.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(
                    attributeName, @"^[A-Za-z][A-Za-z0-9_]*$"))
                return BadRequest(new
                {
                    error = "AttributeName 必须以字母开头，只含字母、数字、下划线"
                });
            if (attributeName.Length > 200)
                return BadRequest(new { error = "AttributeName 过长（最大 200 字符）" });
        }
        else
        {
            attributeName = GenerateAttributeName();
        }

        // ---- 唯一性检查（用户指定的冲突直接 409，自动生成的碰撞重试最多 3 次）----
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var conflict = await _db.AttributeCatalog.AnyAsync(
                a => a.EntityType == req.EntityType
                  && a.AttributeName == attributeName,
                ct);

            if (!conflict) break;

            if (userSpecified)
                return Conflict(new
                {
                    error = $"属性名已存在: {req.EntityType}.{attributeName}"
                });

            attributeName = GenerateAttributeName();
        }

        // ---- 创建 ----
        var def = new AttributeDefinition
        {
            EntityType = req.EntityType,
            AttributeName = attributeName,
            DisplayName = req.DisplayName.Trim(),
            DataType = req.DataType,
            IsRequired = req.IsRequired,
            IsSearchable = req.IsSearchable,
            IsSortable = req.IsSortable,
            IsListVisible = req.IsListVisible,
            DisplayOrder = req.DisplayOrder,
            RefOptionSetId = req.RefOptionSetId,
            DefaultValue = req.DefaultValue,
            AllowedValues = req.AllowedValues is null
                ? null : JsonDocument.Parse(req.AllowedValues.Value.GetRawText()),
            ValidationRule = req.ValidationRule is null
                ? null : JsonDocument.Parse(req.ValidationRule.Value.GetRawText())
        };

        _db.AttributeCatalog.Add(def);
        await _db.SaveChangesAsync(ct);
        _attrCache.Invalidate(req.EntityType);

        return Ok(new { def.AttributeId, def.AttributeName });
    }

    /// <summary>
    /// 生成属性内部标识：`attr_` + 12 位随机 hex（如 attr_3f9a2b1c8d4e）。
    /// </summary>
    private static string GenerateAttributeName()
        => "attr_" + Guid.NewGuid().ToString("N")[..12];

    // ============================================================
    // 属性定义查询与更新
    // ============================================================

    [HttpGet("attributes")]
    public async Task<IActionResult> ListAttributes(
        [FromQuery] string? entityType,
        CancellationToken ct = default)
    {
        var query = _db.AttributeCatalog
            .Include(a => a.RefOptionSet)
            .AsQueryable();

        if (!string.IsNullOrEmpty(entityType))
            query = query.Where(a => a.EntityType == entityType);
        else
            // 独立属性（变量）不属于业务实体类型，默认不进入全局属性列表
            query = query.Where(a => !a.IsStandalone);

        var list = await query
            .OrderBy(a => a.EntityType).ThenBy(a => a.DisplayOrder).ThenBy(a => a.AttributeId)
            .AsNoTracking().ToListAsync(ct);

        return Ok(list.Select(ToAttributeDetailDto));
    }

    [HttpGet("attributes/{id}")]
    public async Task<IActionResult> GetAttribute(string id, CancellationToken ct)
    {
        var def = await _db.AttributeCatalog
            .Include(a => a.RefOptionSet)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.AttributeId == id, ct);
        if (def is null) return NotFound();
        return Ok(ToAttributeDetailDto(def));
    }

    /// <summary>
    /// 更新属性定义。不可修改：AttributeName、DataType。
    /// </summary>
    [HttpPut("attributes/{id}")]
    public async Task<IActionResult> UpdateAttribute(
        string id, [FromBody] UpdateAttributeRequest req, CancellationToken ct)
    {
        var def = await _db.AttributeCatalog.FindAsync(new object[] { id }, ct);
        if (def is null) return NotFound();

        if (req.DisplayName is not null) def.DisplayName = req.DisplayName;
        if (req.IsRequired is not null) def.IsRequired = req.IsRequired.Value;
        if (req.IsSearchable is not null) def.IsSearchable = req.IsSearchable.Value;
        if (req.IsSortable is not null) def.IsSortable = req.IsSortable.Value;
        if (req.IsListVisible is not null) def.IsListVisible = req.IsListVisible.Value;
        if (req.DisplayOrder is not null) def.DisplayOrder = req.DisplayOrder.Value;
        if (req.DefaultValue is not null) def.DefaultValue = req.DefaultValue;

        if (req.AllowedValues is not null)
            def.AllowedValues = JsonDocument.Parse(req.AllowedValues.Value.GetRawText());
        if (req.ValidationRule is not null)
            def.ValidationRule = JsonDocument.Parse(req.ValidationRule.Value.GetRawText());

        // ---- 选项集引用 ----
        if (req.ClearRefOptionSetId)
        {
            def.RefOptionSetId = null;
        }
        else if (req.RefOptionSetId is not null)
        {
            if (def.DataType != EavDataTypes.SingleChoice)
                return BadRequest(new { error = "只有 single_choice 类型可以引用选项集" });

            var exists = await _db.OptionSets.AnyAsync(
                s => s.OptionSetId == req.RefOptionSetId, ct);
            if (!exists) return BadRequest(new { error = $"选项集不存在: {req.RefOptionSetId}" });
            def.RefOptionSetId = req.RefOptionSetId;
        }

        def.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        _attrCache.Invalidate(def.EntityType);
        return NoContent();
    }

    [HttpDelete("attributes/{id}")]
    public async Task<IActionResult> DeleteAttribute(string id, CancellationToken ct)
    {
        var def = await _db.AttributeCatalog.FindAsync(new object[] { id }, ct);
        if (def is null) return NotFound();

        // 独立属性（变量）仍被宿主引用时拒绝删除（逻辑 RESTRICT）
        var referenced = await _db.InodeAttributes
            .AnyAsync(x => x.AttributeId == id, ct);
        if (referenced)
            return BadRequest(new { error = "该属性仍被节点引用，无法删除。请先移除引用。" });

        // 子项为空方可删除本项（不采用级联删除）：该属性已产生实例数据时拒绝
        var hasValues = await _db.AttributeValues.AnyAsync(v => v.AttributeId == id, ct);
        if (hasValues)
            return BadRequest(new { error = "该属性已产生实例数据，无法删除。请先清空该属性的全部数据。" });

        _db.AttributeCatalog.Remove(def);
        await _db.SaveChangesAsync(ct);
        _attrCache.Invalidate(def.EntityType);
        return NoContent();
    }

    // ============================================================
    // DTO 映射
    // ============================================================

    private static AttributeDetailDto ToAttributeDetailDto(AttributeDefinition a) => new(
        a.AttributeId, a.EntityType, a.AttributeName, a.DisplayName, a.DataType,
        a.IsRequired, a.IsSearchable, a.IsSortable,
        a.Version, a.DisplayOrder, a.DefaultValue, a.CreatedAt, a.UpdatedAt,
        a.AllowedValues != null ? a.AllowedValues.RootElement.Clone() : (JsonElement?)null,
        a.ValidationRule != null ? a.ValidationRule.RootElement.Clone() : (JsonElement?)null,
        a.RefOptionSetId, a.RefOptionSet?.SetName, a.RefOptionSet?.DisplayName,
        a.IsListVisible);
}
