using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TreeGraph.Persistence.Data;
using TreeGraph.Api.MessagingSky;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Api.NodeEavSky.Infrastructure;
using TreeGraph.Api.NodeEavSky.Services;
using TreeGraph.Contracts.Messaging;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Controllers;

[ApiController]
[Route("api/eav/{entityType}")]
public class EavController : ControllerBase
{
    private readonly EavWriteService _write;
    private readonly EavReadService _read;
    private readonly EavQueryService _query;
    private readonly IAttributeCache _attrCache;
    private readonly IOptionSetCache _optionSetCache;
    private readonly TreeGraphDbContext _db;
    private readonly IEventPublisher _publisher;
    private readonly JsonSerializerOptions _jsonOptions;

    public EavController(
        EavWriteService write, EavReadService read, EavQueryService query,
        IAttributeCache attrCache,
        IOptionSetCache optionSetCache, TreeGraphDbContext db,
        IEventPublisher publisher,
        IOptions<JsonOptions> jsonOptions)
    {
        _write = write;
        _read = read;
        _query = query;
        _attrCache = attrCache;
        _optionSetCache = optionSetCache;
        _db = db;
        _publisher = publisher;
        _jsonOptions = jsonOptions.Value.JsonSerializerOptions;
    }

    /// <summary>
    /// ★ #3：把 DynamicEntity 映射为 DTO 时带上 UpdatedAt。
    /// UpdatedAt 由 EavReadService.LoadAsync 查询时一并填充到 DynamicEntity。
    /// </summary>
    private DynamicEntityDto ToDto(DynamicEntity entity)
    {
        var dict = new Dictionary<string, JsonElement>();
        foreach (var (k, v) in entity.Properties)
        {
            dict[k] = v is null
                ? JsonDocument.Parse("null").RootElement.Clone()
                : JsonSerializer.SerializeToElement(v, v.GetType(), _jsonOptions);
        }
        return new DynamicEntityDto(
            entity.EntityId, entity.EntityType, dict, entity.UpdatedAt);
    }

    [HttpGet("schema")]
    public async Task<IActionResult> GetSchema(string entityType, CancellationToken ct)
    {
        var defs = _attrCache.GetDefinitions(entityType);
        var kind = await _db.EntityTypes
            .Where(t => t.EntityType == entityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct) ?? EntityTypeKinds.Manual;

        var schema = defs.Select(d => ToSchemaDto(d, kind)).ToList();
        return Ok(new { EntityType = entityType, EntityKind = kind, Attributes = schema });
    }

    [HttpGet("entities/{id}")]
    public async Task<IActionResult> Get(
        string id, string entityType,
        CancellationToken ct)
    {
        var entity = await _read.LoadAsync(id, entityType, ct);
        return Ok(ToDto(entity));
    }

    /// <summary>
    /// PUT 全量替换实体属性（支持乐观锁）。
    ///
    /// ⚠️ 删除语义（务必注意）：本端点为【全量替换】——
    ///   - values 中出现的属性：验证 + 写入
    ///   - values 中值为 null 的属性：删除
    ///   - values 中【未出现】的属性（catalog 中已定义）：一并删除！
    /// 只想更新部分属性时【必须改用 PATCH】，否则未提交属性的既有值将丢失。
    /// </summary>
    [HttpPut("entities/{id}")]
    [IdempotentWrite]
    public async Task<IActionResult> Put(
        string id, string entityType,
        [FromBody] Dictionary<string, JsonElement> values,
        CancellationToken ct)
    {
        var expectedUpdatedAt = ParseExpectedHeader();

        try
        {
            var typedValues = ConvertJsonValues(entityType, values);
            await _write.SaveAsync(id, entityType, typedValues,
                User.Identity?.Name ?? "system",
                HttpContext.TraceIdentifier,
                ct,
                expectedUpdatedAt);

            await _publisher.Publish(new EntityChangedEvent
            {
                EntityType = entityType, EntityId = id, Kind = InodeChangeKind.Saved
            }, ct);
            return NoContent();
        }
        catch (EavConcurrencyException ex)
        {
            return Conflict(new
            {
                error = "并发冲突：实体已被其他用户修改，请刷新后重试",
                currentUpdatedAt = ex.CurrentUpdatedAt,
                expectedUpdatedAt = ex.ExpectedUpdatedAt
            });
        }
        catch (EavConflictException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (EavValidationException ex)
        {
            return BadRequest(new { errors = ex.Errors });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("entities/query")]
    public async Task<IActionResult> Query(
        string entityType, [FromBody] EavQueryRequest request,
        CancellationToken ct)
    {
        request.EntityType = entityType;
        try
        {
            var result = await _query.QueryAsync(request, ct);
            var dto = new PagedResult<DynamicEntityDto>
            {
                Items = result.Items.Select(ToDto).ToList(),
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

    [HttpGet("entities/{id}/history")]
    public async Task<IActionResult> History(
        string id, string entityType,
        [FromQuery] DateTimeOffset? from,
        CancellationToken ct)
    {
        var history = await _read.GetHistoryAsync(id, from, ct);

        var result = history.Select(a => new EntityHistoryDto(
            a.AuditId,
            a.EntityId,
            entityType,
            a.AttributeId,
            a.AttributeName,
            a.OldValue,
            a.NewValue,
            a.ChangeType,
            a.ChangedBy,
            a.ChangedAt,
            a.CorrelationId,
            a.ClientIp)).ToList();

        return Ok(result);
    }

    /// <summary>删除实体（物理删除所有属性值）。实体不存在时返回 404。</summary>
    [HttpDelete("entities/{id}")]
    [IdempotentWrite]
    public async Task<IActionResult> Delete(
        string id, string entityType,
        CancellationToken ct)
    {
        var deleted = await _write.DeleteEntityAsync(
            id, entityType,
            User.Identity?.Name ?? "system",
            HttpContext.TraceIdentifier,
            ct);

        if (!deleted) return NotFound();

        await _publisher.Publish(new EntityChangedEvent
        {
            EntityType = entityType, EntityId = id, Kind = InodeChangeKind.Deleted
        }, ct);
        return NoContent();
    }

    /// <summary>
    /// PATCH 部分更新。
    ///   - values 中未出现的属性：**保持不变**（PUT 是删除）
    ///   - values 中值为 null 的属性：删除（与 PUT 一致）
    /// </summary>
    [HttpPatch("entities/{id}")]
    [IdempotentWrite]
    public async Task<IActionResult> Patch(
        string id, string entityType,
        [FromBody] Dictionary<string, JsonElement> values,
        CancellationToken ct)
    {
        var expectedUpdatedAt = ParseExpectedHeader();

        try
        {
            var typedValues = ConvertJsonValues(entityType, values);
            await _write.PatchAsync(id, entityType, typedValues,
                User.Identity?.Name ?? "system",
                HttpContext.TraceIdentifier,
                ct,
                expectedUpdatedAt);

            await _publisher.Publish(new EntityChangedEvent
            {
                EntityType = entityType, EntityId = id, Kind = InodeChangeKind.Patched
            }, ct);
            return NoContent();
        }
        catch (EavConcurrencyException ex)
        {
            return Conflict(new
            {
                error = "并发冲突：实体已被其他用户修改，请刷新后重试",
                currentUpdatedAt = ex.CurrentUpdatedAt,
                expectedUpdatedAt = ex.ExpectedUpdatedAt
            });
        }
        catch (EavConflictException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (EavValidationException ex)
        {
            return BadRequest(new { errors = ex.Errors });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>批量删除实体。</summary>
    [HttpPost("entities/batch-delete")]
    public async Task<IActionResult> BatchDelete(
        string entityType, [FromBody] BatchDeleteRequest req,
        CancellationToken ct)
    {
        if (req.EntityIds.Count == 0)
        {
            return Ok(new BatchDeleteResultDto(
                Array.Empty<string>(), Array.Empty<string>(), 0));
        }

        var result = await _write.DeleteEntitiesAsync(
            req.EntityIds, entityType,
            User.Identity?.Name ?? "system",
            HttpContext.TraceIdentifier,
            ct);

        foreach (var deletedId in result.Deleted)
        {
            await _publisher.Publish(new EntityChangedEvent
            {
                EntityType = entityType, EntityId = deletedId, Kind = InodeChangeKind.Deleted
            }, ct);
        }

        return Ok(new BatchDeleteResultDto(
            result.Deleted, result.NotFound, result.TotalAttributesDeleted));
    }

    // ---------- 辅助 ----------

    private DateTimeOffset? ParseExpectedHeader()
    {
        var headerValue = Request.Headers["X-Expected-Updated-At"].FirstOrDefault();
        if (string.IsNullOrEmpty(headerValue)) return null;

        if (DateTimeOffset.TryParse(
                headerValue,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.RoundtripKind,
                out var parsed))
            return parsed;

        return null;
    }

    // ---------- Schema 映射 ----------

    private AttributeSchemaDto ToSchemaDto(AttributeDefinition d, string entityKind)
    {
        OptionSetSchemaDto? optionSet = null;
        if (d.DataType == EavDataTypes.SingleChoice && d.RefOptionSetId is { } osid)
        {
            try
            {
                var set = _optionSetCache.GetSet(osid);
                optionSet = new OptionSetSchemaDto(
                    set.OptionSetId, set.SetName, set.DisplayName,
                    set.Items.Select(i => new OptionItemSchemaDto(
                        i.OptionItemId, i.Value, i.Label, i.DisplayOrder, i.IsDefault))
                        .ToList());
            }
            catch (KeyNotFoundException) { }
        }

        return new AttributeSchemaDto(
            d.AttributeName, d.DisplayName, d.DataType,
            d.IsRequired, d.IsSearchable, d.IsSortable, d.DisplayOrder,
            d.AllowedValues?.RootElement.Clone(),
            d.ValidationRule?.RootElement.Clone(),
            optionSet,
            d.IsListVisible,
            entityKind);
    }

    // ---------- 请求体 JsonElement -> 强类型值 ----------

    private Dictionary<string, object?> ConvertJsonValues(
        string entityType, Dictionary<string, JsonElement> values)
    {
        var defs = _attrCache.GetDefinitions(entityType).ToDictionary(d => d.AttributeName);
        var result = new Dictionary<string, object?>();

        // 未知属性不静默丢弃——收集后抛 400，防客户端拼写错误丢数据
        var unknownKeys = values.Keys.Where(k => !defs.ContainsKey(k)).ToList();
        if (unknownKeys.Count > 0)
        {
            throw new EavValidationException(unknownKeys
                .Select(k => new ValidationError(k, "未知属性"))
                .ToList());
        }

        foreach (var (name, elem) in values)
        {
            result[name] = ConvertJsonElement(elem, defs[name]);
        }

        return result;
    }

    private object? ConvertJsonElement(JsonElement elem, AttributeDefinition def)
    {
        if (elem.ValueKind == JsonValueKind.Null) return null;

        return def.DataType switch
        {
            EavDataTypes.Int or EavDataTypes.Decimal => ParseNumericJson(elem),
            EavDataTypes.Bool => elem.GetBoolean(),
            EavDataTypes.Datetime => elem.GetDateTimeOffset(),
            EavDataTypes.Date => DateOnly.Parse(elem.GetString()!),
            EavDataTypes.Time => TimeOnly.Parse(elem.GetString()!),
            EavDataTypes.String => elem.GetString(),
            EavDataTypes.Json => JsonDocument.Parse(elem.GetRawText()),
            EavDataTypes.File => JsonDocument.Parse(elem.GetRawText()),
            EavDataTypes.Location => EavRequestBodyConverter.ParseLocation(elem),
            EavDataTypes.PropertyTree => EavRequestBodyConverter.ParsePropertyTree(elem),
            _ => elem.GetString()
        };
    }

    private static decimal ParseNumericJson(JsonElement elem)
    {
        if (elem.ValueKind == JsonValueKind.Number)
            return elem.GetDecimal();

        throw new ArgumentException("数值格式错误");
    }
}
