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
    private readonly EavWriteService _write;
    private readonly EavReadService _read;
    private readonly BindingPayloadService _payload;
    private readonly TreeGraphDbContext _db;
    private readonly IEventPublisher _publishEndpoint;

    public InodeEavFacade(
        IInodeEntityService inodeEntities,
        EavWriteService write,
        EavReadService read,
        BindingPayloadService payload,
        TreeGraphDbContext db,
        IEventPublisher publishEndpoint)
    {
        _inodeEntities = inodeEntities;
        _write = write;
        _read = read;
        _payload = payload;
        _db = db;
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
    // 便利方法：加载某 iNode 下所有绑定的实体
    // ============================================================

    /// <summary>加载某 iNode 下所有绑定对应的实体（同类型可多条）。</summary>
    public async Task<IReadOnlyList<DynamicEntity>> LoadAllByInodeAsync(
        string inodeId,
        CancellationToken ct = default)
    {
        var bindings = await _inodeEntities.ListBindingsAsync(inodeId, ct);
        if (bindings.Count == 0) return Array.Empty<DynamicEntity>();

        var result = new List<DynamicEntity>(bindings.Count);
        foreach (var b in bindings)
        {
            var kind = await GetKindAsync(b.EntityType, ct);
            DynamicEntity? entity = EntityTypeKinds.IsPayload(kind)
                ? await LoadPayloadEntityAsync(b, ct)
                : await _read.LoadAsync(b.EntityId, b.EntityType, ct);
            if (entity is not null) result.Add(entity);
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

    private Task PublishAsync(
        string inodeId, InodeChangeKind kind, CancellationToken ct)
        => _publishEndpoint.Publish(new InodeChangedEvent
        {
            InodeId = inodeId,
            Kind = kind
        }, ct);
}
