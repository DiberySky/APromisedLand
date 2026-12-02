using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TreeGraph.Api.NodeEavSky.Services;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Controllers;

/// <summary>
/// 表格行端点。行按「表实体」定位：
///   /api/eav/tables/{tableEntityId}/rows
/// 表实例 = 宿主上 kind=table 的一条绑定（entity_id 即 tableEntityId）；
/// 行自身的属性值仍走 EAV（entity_id = row_entity_id）。
/// </summary>
[ApiController]
[Route("api/eav/tables/{tableEntityId}")]
public class TableRowsController : ControllerBase
{
    private readonly ITableRowService _rows;
    private readonly EavReadService _read;

    public TableRowsController(ITableRowService rows, EavReadService read)
    {
        _rows = rows;
        _read = read;
    }

    /// <summary>列出表实例下的全部行（含属性值）。</summary>
    [HttpGet("rows")]
    public async Task<IActionResult> List(string tableEntityId, CancellationToken ct)
    {
        var rows = await _rows.ListAsync(tableEntityId, ct);
        var result = new List<TableRowDto>(rows.Count);
        if (rows.Count == 0) return Ok(result);

        var entityType = await _rows.GetEntityTypeAsync(tableEntityId, ct);

        foreach (var row in rows)
        {
            var entity = await _read.LoadAsync(row.RowEntityId, entityType, ct);
            result.Add(new TableRowDto(
                row.RowEntityId,
                row.TableEntityId,
                row.DisplayOrder,
                row.CreatedAt,
                ToJsonDict(entity),
                entity.UpdatedAt));
        }

        return Ok(result);
    }

    /// <summary>新建空行（属性值随后由 /api/eav/{entityType}/entities/{id} 写入）。</summary>
    [HttpPost("rows")]
    public async Task<IActionResult> Create(string tableEntityId, CancellationToken ct)
    {
        try
        {
            var row = await _rows.CreateAsync(
                tableEntityId,
                User.Identity?.Name ?? "system",
                HttpContext.TraceIdentifier,
                ct);

            return Created(
                $"/api/eav/tables/{tableEntityId}/rows/{row.RowEntityId}",
                new { rowEntityId = row.RowEntityId });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>删除行（连同行实体的属性值）。</summary>
    [HttpDelete("rows/{rowEntityId}")]
    public async Task<IActionResult> Delete(
        string tableEntityId, string rowEntityId, CancellationToken ct)
    {
        try
        {
            var ok = await _rows.DeleteAsync(
                tableEntityId, rowEntityId,
                User.Identity?.Name ?? "system",
                HttpContext.TraceIdentifier,
                ct);

            return ok ? Ok(new { action = "deleted" }) : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    /// <summary>更新行显示顺序。</summary>
    [HttpPatch("rows/{rowEntityId}/order")]
    public async Task<IActionResult> Reorder(
        string tableEntityId, string rowEntityId,
        [FromBody] ReorderBindingRequest request,
        CancellationToken ct)
    {
        var ok = await _rows.UpdateOrderAsync(
            tableEntityId, rowEntityId, request.DisplayOrder, ct);
        return ok ? NoContent() : NotFound();
    }

    // ============================================================
    // 辅助
    // ============================================================

    private static Dictionary<string, JsonElement> ToJsonDict(DynamicEntity e)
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