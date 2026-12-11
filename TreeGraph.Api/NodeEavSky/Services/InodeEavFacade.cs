using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Api.MessagingSky;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Contracts.Messaging;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Api.NodeEavSky.Services;

/// <summary>
/// iNode 视角 → EAV 管道的转发层。
///
/// 职责：
///   1. 以「命名绑定」为单位读写：binding_id → (entity_type, entity_id)
///   2. 调用现有 EAV 服务（签名完全不变）
///   3. 删除绑定 = 删绑定行 + 删该绑定私有的 EAV 数据
///
/// 不做验证/写库逻辑，纯转发，便于维护。
/// </summary>
public class InodeEavFacade
{
    private readonly IInodeEntityService _inodeEntities;
    private readonly IInodeAttributeService _inodeAttributes;
    private readonly EavWriteService _write;
    private readonly EavReadService _read;
    private readonly BindingPayloadService _payload;
    private readonly TreeGraphDbContext _db;
    private readonly IAttributeCache _attrCache;
    private readonly IEventPublisher _publishEndpoint;

    public InodeEavFacade(
        IInodeEntityService inodeEntities,
        IInodeAttributeService inodeAttributes,
        EavWriteService write,
        EavReadService read,
        BindingPayloadService payload,
        TreeGraphDbContext db,
        IAttributeCache attrCache,
        IEventPublisher publishEndpoint)
    {
        _inodeEntities = inodeEntities;
        _inodeAttributes = inodeAttributes;
        _write = write;
        _read = read;
        _payload = payload;
        _db = db;
        _attrCache = attrCache;
        _publishEndpoint = publishEndpoint;
    }

    // ============================================================
    // 读取
    // ============================================================

    /// <summary>
    /// 按 (inodeId, bindingId) 读绑定对应的实体。
    /// 绑定不存在或不属于该 iNode 时返回 null。
    /// </summary>
    public async Task<DynamicEntity?> LoadAsync(
        string inodeId, string bindingId,
        CancellationToken ct = default)
    {
        var binding = await _inodeEntities.GetBindingAsync(inodeId, bindingId, ct);
        if (binding is null) return null;

        var kind = await GetKindAsync(binding.EntityType, ct);
        if (EntityTypeKinds.IsPayload(kind))
            return await LoadPayloadEntityAsync(binding, ct);

        return await _read.LoadAsync(binding.EntityId, binding.EntityType, ct);
    }

    /// <summary>按绑定读审计历史。</summary>
    public async Task<List<AttributeAuditLog>> GetHistoryAsync(
        string inodeId, string bindingId,
        DateTimeOffset? from = null,
        CancellationToken ct = default)
    {
        var binding = await _inodeEntities.GetBindingAsync(inodeId, bindingId, ct);
        if (binding is null) return new List<AttributeAuditLog>();

        return await _read.GetHistoryAsync(binding.EntityId, from, ct);
    }

    // ============================================================
    // 写入
    // ============================================================

    /// <summary>新建命名绑定（含该绑定私有的实体）。</summary>
    public async Task<(string BindingId, string EntityId)> CreateBindingAsync(
        string inodeId, string entityType, string name,
        CancellationToken ct = default)
    {
        var result = await _inodeEntities.CreateBindingAsync(inodeId, entityType, name, ct);
        // ★ 新绑定可能改变主绑定选取（同 EntityType 按 DisplayOrder→BindingId 取主），须触发派生重算
        await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
        return result;
    }

    public async Task<bool> RenameBindingAsync(
        string inodeId, string bindingId, string newName,
        CancellationToken ct = default)
    {
        var ok = await _inodeEntities.RenameBindingAsync(inodeId, bindingId, newName, ct);
        if (ok) await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
        return ok;
    }

    public async Task<bool> ReorderBindingAsync(
        string inodeId, string bindingId, int displayOrder,
        CancellationToken ct = default)
    {
        var ok = await _inodeEntities.UpdateBindingOrderAsync(inodeId, bindingId, displayOrder, ct);
        // ★ DisplayOrder 是主绑定第一排序键，变更可能换主绑定，须触发派生重算
        if (ok) await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
        return ok;
    }

    public async Task SaveAsync(
        string inodeId, string bindingId,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default,
        DateTimeOffset? expectedUpdatedAt = null)
    {
        var binding = await RequireBindingAsync(inodeId, bindingId, ct);
        var kind = await GetKindAsync(binding.EntityType, ct);

        if (EntityTypeKinds.IsPayload(kind))
        {
            if (kind == EntityTypeKinds.File)
                await ValidateFilePayloadAsync(binding.EntityType, values, ct);

            // 文件/定位不参与 EAV 检索，无需发布索引事件
            await _payload.SaveAsync(binding.EntityId, ToJsonValues(values),
                replaceAll: true, expectedUpdatedAt, ct);
            return;
        }

        await _write.SaveAsync(binding.EntityId, binding.EntityType, values,
            changedBy, correlationId, ct, expectedUpdatedAt);
        await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
    }

    public async Task PatchAsync(
        string inodeId, string bindingId,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default,
        DateTimeOffset? expectedUpdatedAt = null)
    {
        var binding = await RequireBindingAsync(inodeId, bindingId, ct);
        var kind = await GetKindAsync(binding.EntityType, ct);

        if (EntityTypeKinds.IsPayload(kind))
        {
            if (kind == EntityTypeKinds.File)
                await ValidateFilePayloadAsync(binding.EntityType, values, ct);

            await _payload.SaveAsync(binding.EntityId, ToJsonValues(values),
                replaceAll: false, expectedUpdatedAt, ct);
            return;
        }

        await _write.PatchAsync(binding.EntityId, binding.EntityType, values,
            changedBy, correlationId, ct, expectedUpdatedAt);
        await PublishAsync(inodeId, InodeChangeKind.Patched, ct);
    }

    /// <summary>删除绑定：删该绑定私有的 EAV 数据 + 删绑定行。</summary>
    public async Task<bool> DeleteAsync(
        string inodeId, string bindingId,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        var binding = await _inodeEntities.GetBindingAsync(inodeId, bindingId, ct);
        if (binding is null) return false;

        var kind = await GetKindAsync(binding.EntityType, ct);
        if (EntityTypeKinds.IsPayload(kind))
        {
            await _payload.DeleteAsync(binding.EntityId, ct);
            await _inodeEntities.DeleteBindingAsync(inodeId, bindingId, ct);
            return true;
        }

        await _write.DeleteEntityAsync(
            binding.EntityId, binding.EntityType, changedBy, correlationId, ct);
        await _inodeEntities.DeleteBindingAsync(inodeId, bindingId, ct);

        await PublishAsync(inodeId, InodeChangeKind.Deleted, ct);
        return true;
    }

    // ============================================================
    // 属性级引用（变量）：宿主直接引用单个属性定义
    // ============================================================

    /// <summary>按 (inodeId, bindingId) 加载变量引用的属性值。</summary>
    public async Task<DynamicEntity?> LoadAttributeAsync(
        string inodeId, string bindingId,
        CancellationToken ct = default)
    {
        var row = await _inodeAttributes.GetAsync(inodeId, bindingId, ct);
        if (row is null) return null;

        return await _read.LoadAsync(row.EntityId, StandaloneAttributes.EntityType, ct);
    }

    /// <summary>按变量引用取审计历史。</summary>
    public async Task<List<AttributeAuditLog>> GetAttributeHistoryAsync(
        string inodeId, string bindingId,
        DateTimeOffset? from = null,
        CancellationToken ct = default)
    {
        var row = await _inodeAttributes.GetAsync(inodeId, bindingId, ct);
        if (row is null) return new List<AttributeAuditLog>();

        return await _read.GetHistoryAsync(row.EntityId, from, ct);
    }

    /// <summary>
    /// 一次完成「建定义 + 建引用 + 写初值」：
    ///   - 同名同类型的独立属性定义已存在时直接复用；
    ///   - 同名但类型不同则拒绝，避免显示名歧义；
    ///   - 初值复用 EavWriteService 写入（审计 / 校验 / 事务一并生效）。
    /// </summary>
    public async Task<(InodeAttribute Row, AttributeDefinition Definition)>
        CreateAttributeBindingAsync(
        string inodeId, string name, string dataType, string? initialValue,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(inodeId))
            throw new ArgumentException("inodeId 不能为空", nameof(inodeId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("属性名不能为空", nameof(name));
        if (!EavDataTypes.IsStandaloneReferencable(dataType))
            throw new ArgumentException(
                "该属性只支持标量与单选类型（字符串/整数/小数/布尔/日期/时间/JSON/单选）",
                nameof(dataType));

        var trimmed = name.Trim();

        // 宿主内绑定名全局唯一（跨类型绑定与变量引用）
        if (await _inodeEntities.IsNameUsedByTypeBindingAsync(inodeId, trimmed, ct))
            throw new InvalidOperationException(
                $"节点上已存在名为「{trimmed}」的绑定，请换一个属性名");
        if (await _inodeEntities.IsNameUsedByAttributeBindingAsync(inodeId, trimmed, null, ct))
            throw new InvalidOperationException(
                $"节点上已存在名为「{trimmed}」的属性，请换一个属性名");

        // 复用同名同类型的独立属性定义；同名不同类型视为冲突
        var def = await _db.AttributeCatalog.FirstOrDefaultAsync(
            a => a.EntityType == StandaloneAttributes.EntityType
                 && a.DisplayName == trimmed, ct);

        if (def is not null && def.DataType != dataType)
            throw new InvalidOperationException(
                $"已存在同名属性「{trimmed}」（类型 {def.DataType}），请更换名称或类型");

        if (def is null)
        {
            def = new AttributeDefinition
            {
                EntityType = StandaloneAttributes.EntityType,
                AttributeName = await GenerateStandaloneAttributeNameAsync(ct),
                DisplayName = trimmed,
                DataType = dataType,
                IsStandalone = true,
                IsSearchable = true,
                IsSortable = true,
                IsListVisible = false
            };

            _db.AttributeCatalog.Add(def);
            await _db.SaveChangesAsync(ct);
        }

        // 缓存读取走独立连接，读不到本事务未提交的新定义，需显式并入
        _attrCache.UpsertDefinition(def);

        try
        {
            var row = await _inodeAttributes.CreateAsync(
                inodeId, def.AttributeId, nameOverride: null, ct);

            if (!string.IsNullOrWhiteSpace(initialValue))
            {
                var typed = ParseInitialValue(initialValue, dataType);
                await _write.PatchAsync(row.EntityId, StandaloneAttributes.EntityType,
                    new Dictionary<string, object?> { [def.AttributeName] = typed },
                    changedBy, correlationId, ct);
            }

            await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
            return (row, def);
        }
        catch
        {
            // 失败整体回滚：清掉可能已并入的未提交定义，避免缓存出现幻影
            _attrCache.Invalidate(StandaloneAttributes.EntityType);
            throw;
        }
    }

    /// <summary>PATCH 变量引用的属性值（键为属性内部名）。</summary>
    public async Task PatchAttributeAsync(
        string inodeId, string bindingId,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default,
        DateTimeOffset? expectedUpdatedAt = null)
    {
        var row = await RequireAttributeAsync(inodeId, bindingId, ct);

        await _write.PatchAsync(row.EntityId, StandaloneAttributes.EntityType, values,
            changedBy, correlationId, ct, expectedUpdatedAt);
        await PublishAsync(inodeId, InodeChangeKind.Patched, ct);
    }

    /// <summary>重命名变量（仅改显示名覆盖；不删属性定义）。</summary>
    public async Task<bool> RenameAttributeAsync(
        string inodeId, string bindingId, string? nameOverride,
        CancellationToken ct = default)
    {
        var row = await _inodeAttributes.GetAsync(inodeId, bindingId, ct);
        if (row is null) return false;

        var trimmed = string.IsNullOrWhiteSpace(nameOverride)
            ? null : nameOverride.Trim();

        if (trimmed is not null)
        {
            var typeUsed = await _inodeEntities.IsNameUsedByTypeBindingAsync(
                inodeId, trimmed, ct);
            var attributeUsed = await _inodeEntities.IsNameUsedByAttributeBindingAsync(
                inodeId, trimmed, bindingId, ct);

            if (typeUsed || attributeUsed)
                throw new InvalidOperationException(
                    $"节点上已存在名为「{trimmed}」的绑定，请换一个名称");
        }

        return await _inodeAttributes.RenameAsync(inodeId, bindingId, trimmed, ct);
    }

    /// <summary>更新变量显示顺序（与类型绑定共用宿主级序列）。</summary>
    public async Task<bool> ReorderAttributeAsync(
        string inodeId, string bindingId, int displayOrder,
        CancellationToken ct = default)
    {
        var ok = await _inodeAttributes.UpdateOrderAsync(
            inodeId, bindingId, displayOrder, ct);
        if (ok) await PublishAsync(inodeId, InodeChangeKind.Saved, ct);
        return ok;
    }

    /// <summary>删除变量引用：删除私有属性值 + 删除引用行（不删属性定义）。</summary>
    public async Task<bool> DeleteAttributeAsync(
        string inodeId, string bindingId,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        var row = await _inodeAttributes.GetAsync(inodeId, bindingId, ct);
        if (row is null) return false;

        await _write.DeleteEntityAsync(
            row.EntityId, StandaloneAttributes.EntityType,
            changedBy, correlationId, ct);
        await _inodeAttributes.DeleteAsync(inodeId, bindingId, ct);

        await PublishAsync(inodeId, InodeChangeKind.Deleted, ct);
        return true;
    }

    // ============================================================
    // 便利方法：加载某 iNode 下所有绑定的实体
    // ============================================================

    /// <summary>加载某 iNode 下所有绑定对应的实体（同类型可多条，含变量引用）。</summary>
    public async Task<IReadOnlyList<DynamicEntity>> LoadAllByInodeAsync(
        string inodeId,
        CancellationToken ct = default)
    {
        var bindings = await _inodeEntities.ListBindingsAsync(inodeId, ct);
        var attributes = await _inodeAttributes.ListAsync(inodeId, ct);
        if (bindings.Count == 0 && attributes.Count == 0)
            return Array.Empty<DynamicEntity>();

        var result = new List<DynamicEntity>(bindings.Count + attributes.Count);
        foreach (var b in bindings)
        {
            var kind = await GetKindAsync(b.EntityType, ct);
            DynamicEntity? entity = EntityTypeKinds.IsPayload(kind)
                ? await LoadPayloadEntityAsync(b, ct)
                : await _read.LoadAsync(b.EntityId, b.EntityType, ct);
            if (entity is not null) result.Add(entity);
        }

        foreach (var a in attributes)
        {
            result.Add(await _read.LoadAsync(
                a.EntityId, StandaloneAttributes.EntityType, ct));
        }

        return result;
    }

    // ============================================================
    // 内部
    // ============================================================

    private async Task<string> GetKindAsync(
        string entityType, CancellationToken ct)
        => await _db.EntityTypes
            .Where(t => t.EntityType == entityType)
            .Select(t => t.Kind)
            .FirstOrDefaultAsync(ct) ?? EntityTypeKinds.Manual;

    /// <summary>
    /// 按实体类型的文件约束逐个校验 payload.files（扩展名 / 体积），
    /// 违规抛 <see cref="EavValidationException"/>；无约束或未写入文件时放行。
    /// </summary>
    private async Task ValidateFilePayloadAsync(
        string entityType, Dictionary<string, object?> values, CancellationToken ct)
    {
        if (!values.TryGetValue("files", out var raw) || raw is null) return;

        var ruleDoc = await _db.EntityTypes
            .Where(t => t.EntityType == entityType)
            .Select(t => t.ValidationRule)
            .FirstOrDefaultAsync(ct);
        if (ruleDoc is null) return;

        var value = raw is JsonElement el
            ? el
            : JsonSerializer.SerializeToElement(raw, raw.GetType());
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new EavValidationException(new List<ValidationError>
            {
                new("files", "文件列表格式不正确（应为数组）")
            });
        }

        var errors = new List<ValidationError>();
        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            foreach (var message in FileConstraints.ValidateValue(item, ruleDoc.RootElement))
                errors.Add(new ValidationError($"files[{index}]", message));
            index++;
        }

        if (errors.Count > 0)
            throw new EavValidationException(errors);
    }

    /// <summary>把 binding_payload 的 JSON 对象还原成 DynamicEntity 属性。</summary>
    private async Task<DynamicEntity> LoadPayloadEntityAsync(
        InodeEntity binding, CancellationToken ct)
    {
        var entity = new DynamicEntity(binding.EntityId, binding.EntityType);
        var row = await _payload.GetAsync(binding.EntityId, ct);
        if (row is null) return entity;

        entity.UpdatedAt = row.UpdatedAt;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                row.PayloadJson);
            if (values is not null)
            {
                foreach (var (key, value) in values)
                    entity.SetProperty(key, value);
            }
        }
        catch (JsonException)
        {
            // 损坏的 payload 视为空值，避免读接口整体失败
        }
        return entity;
    }

    /// <summary>payload 写入统一使用 JSON 值（保持原始结构）。</summary>
    private static Dictionary<string, JsonElement> ToJsonValues(
        Dictionary<string, object?> values)
    {
        var result = new Dictionary<string, JsonElement>();
        foreach (var (key, value) in values)
        {
            result[key] = value is null
                ? JsonSerializer.SerializeToElement<object?>(null)
                : JsonSerializer.SerializeToElement(value, value.GetType());
        }
        return result;
    }

    private async Task<InodeEntity> RequireBindingAsync(
        string inodeId, string bindingId, CancellationToken ct)
    {
        var binding = await _inodeEntities.GetBindingAsync(inodeId, bindingId, ct);
        if (binding is null)
            throw new InvalidOperationException(
                $"节点 {inodeId} 下不存在绑定 {bindingId}");
        return binding;
    }

    private async Task<InodeAttribute> RequireAttributeAsync(
        string inodeId, string bindingId, CancellationToken ct)
    {
        var row = await _inodeAttributes.GetAsync(inodeId, bindingId, ct);
        if (row is null)
            throw new InvalidOperationException(
                $"节点 {inodeId} 下不存在属性引用 {bindingId}");
        return row;
    }

    /// <summary>生成独立属性内部标识：attr_ + 12 位 hex（同类型下唯一）。</summary>
    private async Task<string> GenerateStandaloneAttributeNameAsync(
        CancellationToken ct)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var name = "attr_" + Guid.NewGuid().ToString("N")[..12];
            var exists = await _db.AttributeCatalog.AnyAsync(
                a => a.EntityType == StandaloneAttributes.EntityType
                     && a.AttributeName == name, ct);
            if (!exists) return name;
        }

        throw new InvalidOperationException("生成属性标识失败，请重试");
    }

    /// <summary>按数据类型解析初值文本（UI 只需输入原始文本）。</summary>
    private static object ParseInitialValue(string raw, string dataType)
    {
        var text = raw.Trim();
        try
        {
            return dataType switch
            {
                EavDataTypes.Int => long.Parse(
                    text, NumberStyles.Integer, CultureInfo.InvariantCulture),
                EavDataTypes.Decimal => decimal.Parse(
                    text, NumberStyles.Number, CultureInfo.InvariantCulture),
                EavDataTypes.Bool => bool.Parse(text),
                EavDataTypes.Datetime => DateTimeOffset.Parse(
                    text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                EavDataTypes.Date => DateOnly.Parse(
                    text, CultureInfo.InvariantCulture),
                EavDataTypes.Time => TimeOnly.Parse(
                    text, CultureInfo.InvariantCulture),
                EavDataTypes.Json => JsonDocument.Parse(text),
                _ => text
            };
        }
        catch (Exception ex) when (
            ex is FormatException or JsonException or ArgumentException)
        {
            throw new ArgumentException($"初值「{raw}」与类型 {dataType} 不匹配");
        }
    }

    private Task PublishAsync(
        string inodeId, InodeChangeKind kind, CancellationToken ct)
        => _publishEndpoint.Publish(new InodeChangedEvent
        {
            InodeId = inodeId,
            Kind = kind
        }, ct);
}
