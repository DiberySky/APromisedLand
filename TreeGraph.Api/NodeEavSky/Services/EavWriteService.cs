using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Api.MessagingSky;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Contracts.Messaging;
using TreeGraph.Shared.NodeEavSky;
using TreeGraph.Shared.NodeEavSky.Dtos;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Api.NodeEavSky.Services;

/// <summary>写入服务：验证 -> 插入/更新/删除 -> 审计（同一事务提交）</summary>
public class EavWriteService
{
    private readonly TreeGraphDbContext _db;
    private readonly IAttributeCache _attrCache;
    private readonly EavValidationService _validator;
    private readonly IOptionSetCache _optionSetCache;
    private readonly IFileStorageDeleter _fileDeleter;
    private readonly IEventPublisher _publisher;
    private readonly TreeGraphRequestTransaction _requestTransaction;
    private readonly ILogger<EavWriteService> _logger;

    public EavWriteService(
        TreeGraphDbContext db,
        IAttributeCache attrCache,
        EavValidationService validator,
        IOptionSetCache optionSetCache,
        IFileStorageDeleter fileDeleter,
        IEventPublisher publisher,
        TreeGraphRequestTransaction requestTransaction,
        ILogger<EavWriteService> logger)
    {
        _db = db;
        _attrCache = attrCache;
        _validator = validator;
        _optionSetCache = optionSetCache;
        _fileDeleter = fileDeleter;
        _publisher = publisher;
        _requestTransaction = requestTransaction;
        _logger = logger;
    }

    /// <summary>
    /// 保存实体属性（全量替换语义）。
    ///
    /// 语义：
    ///   - values 中出现的键：验证 + 写入
    ///   - values 中值为 null 的键：删除该属性
    ///   - values 中未出现的键（但 catalog 中定义的属性）：**删除**
    ///
    /// ★ 乐观锁：expectedUpdatedAt 非 null 时，比对 DB 中该实体的
    ///   max(AttributeValue.UpdatedAt)。**用 UtcDateTime 比较**，
    ///   避免客户端回传时携带不同 offset（如本地 +08:00）导致误判。
    ///
    /// ★ 未知属性：values 中出现 catalog 未定义的属性名时返回 400，
    ///   而非静默丢弃（防客户端拼写错误导致数据丢失）。
    /// </summary>
    public Task SaveAsync(
        string entityId, string entityType,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default,
        DateTimeOffset? expectedUpdatedAt = null)
        => SaveCoreAsync(entityId, entityType, values,
            changedBy, correlationId, ct, expectedUpdatedAt,
            fullReplace: true);

    /// <summary>
    /// 部分更新实体属性（PATCH 语义）。
    ///
    /// 语义：
    ///   - values 中出现的键：验证 + 写入
    ///   - values 中值为 null 的键：删除该属性
    ///   - values 中未出现的键：**保持原值不动**
    ///
    /// 与 SaveAsync 的差异仅在"未提供的属性"处理上。
    /// 乐观锁、未知属性检查、验证流程与 SaveAsync 完全一致。
    /// </summary>
    public Task PatchAsync(
        string entityId, string entityType,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default,
        DateTimeOffset? expectedUpdatedAt = null)
        => SaveCoreAsync(entityId, entityType, values,
            changedBy, correlationId, ct, expectedUpdatedAt,
            fullReplace: false);

    /// <summary>
    /// Save / Patch 的公共核心逻辑。
    ///
    /// - fullReplace = true  → 未提供的键（catalog 中定义）将被删除（PUT 语义）
    /// - fullReplace = false → 未提供的键保持不动（PATCH 语义）
    /// </summary>
    private async Task SaveCoreAsync(
        string entityId, string entityType,
        Dictionary<string, object?> values,
        string changedBy, string? correlationId,
        CancellationToken ct,
        DateTimeOffset? expectedUpdatedAt,
        bool fullReplace)
    {
        // ---- -1. Entity Id 格式校验（GUID 字符串）----
        if (!Guid.TryParse(entityId, out _))
            throw new EavValidationException(new List<ValidationError>
                { new("id", "Entity Id 必须是 GUID 格式") });

        var definitions = _attrCache.GetDefinitions(entityType)
            .ToDictionary(d => d.AttributeName);

        // ---- 0. 未知属性检查 ----
        var unknownKeys = values.Keys
            .Where(k => !definitions.ContainsKey(k))
            .ToList();
        if (unknownKeys.Count > 0)
        {
            throw new EavValidationException(unknownKeys
                .Select(k => new ValidationError(k, "未知属性"))
                .ToList());
        }

        // ---- 1. 乐观锁检测（用 UtcDateTime 语义比较）----
        if (expectedUpdatedAt is { } expected)
        {
            var currentMaxValues = await _db.AttributeValues
                .Where(v => v.EntityId == entityId)
                .MaxAsync(v => (DateTimeOffset?)v.UpdatedAt, ct);
            // property_tree 挂载/卸载也改变实体状态：合并映射表 CreatedAt 上界
            var currentMaxTreeRoots = await _db.EavTreeRoots
                .Where(x => x.EntityId == entityId)
                .MaxAsync(x => (DateTimeOffset?)x.CreatedAt, ct);
            DateTimeOffset? currentMax = null;
            foreach (var m in new[] { currentMaxValues, currentMaxTreeRoots })
            {
                if (m is { } v && (currentMax is null || v > currentMax)) currentMax = v;
            }

            // ★ 修复：DateTimeOffset.!= 会比较 instant + offset，
            //   同一瞬间但 offset 不同会误判冲突。改用 UtcDateTime。
            if (currentMax is null
                || currentMax.Value.UtcDateTime != expected.UtcDateTime)
            {
                throw new EavConcurrencyException(
                    expected, currentMax ?? DateTimeOffset.MinValue);
            }
        }

        // ---- 2. 验证提供的值 ----
        var validationErrors = new List<ValidationError>();
        foreach (var def in definitions.Values)
        {
            values.TryGetValue(def.AttributeName, out var rawValue);

            // PATCH 模式下：未提供的键不参与必填检查
            var provided = values.ContainsKey(def.AttributeName);
            if (!fullReplace && !provided) continue;

            if (def.IsRequired && rawValue is null)
            {
                if (def.DataType == EavDataTypes.SingleChoice
                    && def.RefOptionSetId is { } sid
                    && _optionSetCache.GetSet(sid).Items.Any(i => i.IsDefault))
                    continue;

                validationErrors.Add(new(def.AttributeName, "必填字段未提供"));
                continue;
            }

            if (rawValue is null) continue;

            var r = _validator.ValidateBaseValue(def, rawValue);
            if (!r.IsValid) validationErrors.AddRange(r.Errors);
        }
        if (validationErrors.Count > 0)
            throw new EavValidationException(validationErrors);

        var existing = await _db.AttributeValues
            .Where(v => v.EntityId == entityId)
            .ToListAsync(ct);
        var existingMap = existing.ToDictionary(v => v.AttributeId);

        var audits = new List<AttributeAuditLog>();
        var now = DateTimeOffset.UtcNow;

        // ---- 3. 处理显式提供的值 ----
        foreach (var (name, rawValue) in values)
        {
            if (!definitions.TryGetValue(name, out var def)) continue;

            var valueToWrite = rawValue;
            if (def.DataType == EavDataTypes.SingleChoice && valueToWrite is null
                && def.RefOptionSetId is { } osid)
            {
                valueToWrite = _optionSetCache.GetSet(osid)
                    .Items.FirstOrDefault(i => i.IsDefault)?.Value;
            }

            // property_tree：容器型，值不落 attribute_values，挂载关系走 eav_tree_roots 映射表。
            // 显式提供即"挂载"（rootNode 不存在则自动建根）；显式 null 走删除守卫。
            if (def.DataType == EavDataTypes.PropertyTree)
            {
                await ApplyPropertyTreeAsync(entityId, def, valueToWrite,
                    audits, changedBy, correlationId, now, ct);
                continue;
            }

            existingMap.TryGetValue(def.AttributeId, out var existingValue);

            // 显式 null 走删除路径
            if (valueToWrite is null)
            {
                if (existingValue is not null)
                {
                    _db.AttributeValues.Remove(existingValue);
                    audits.Add(CreateAudit(entityId, def,
                        SerializeForAudit(existingValue, def), null, "Delete",
                        changedBy, correlationId, now));
                }
                continue;
            }

            if (existingValue is null)
            {
                existingValue = new AttributeValue
                {
                    // ValueId 为空字符串 → 触发 DB DEFAULT gen_random_uuid()（HasSentinel 语义）
                    EntityId = entityId,
                    AttributeId = def.AttributeId,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                SetTypedValue(existingValue, def, valueToWrite);
                _db.AttributeValues.Add(existingValue);
                audits.Add(CreateAudit(entityId, def,
                    null, SerializeForAudit(existingValue, def),
                    "Insert", changedBy, correlationId, now));
            }
            else
            {
                var oldSerialized = SerializeForAudit(existingValue, def);
                ClearValueColumns(existingValue);
                SetTypedValue(existingValue, def, valueToWrite);
                existingValue.UpdatedAt = now;

                var newSerialized = SerializeForAudit(existingValue, def);
                if (oldSerialized != newSerialized)
                {
                    audits.Add(CreateAudit(entityId, def,
                        oldSerialized, newSerialized, "Update",
                        changedBy, correlationId, now));
                }
            }
        }

        // ---- 4. PUT 语义：未提供的属性 → 删除 ----
        if (fullReplace)
        {
            foreach (var def in definitions.Values)
            {
                if (values.ContainsKey(def.AttributeName)) continue;

                // property_tree 未提供：卸载（有子节点守卫拒删，空树连根清除）
                if (def.DataType == EavDataTypes.PropertyTree)
                {
                    await ApplyPropertyTreeAsync(entityId, def, null,
                        audits, changedBy, correlationId, now, ct);
                    continue;
                }

                if (existingMap.TryGetValue(def.AttributeId, out var oldVal))
                {
                    _db.AttributeValues.Remove(oldVal);
                    audits.Add(CreateAudit(entityId, def,
                        SerializeForAudit(oldVal, def), null, "Delete",
                        changedBy, correlationId, now));
                }
            }
        }

        _db.AttributeAuditLogs.AddRange(audits);
        await _db.SaveChangesAsync(ct);

        }

    /// <summary>
    /// property_tree：值不落 attribute_values，挂载关系存 eav_tree_roots 映射表
    /// （映射 id 即 rootNode.Id，与 nodes / eav_trees 共享主键）。
    /// 值为 <see cref="PropertyTreeValue"/> { rootId, name }：
    ///   - 未挂载：name 必填建专属根（rootId 提供则挂载已有树并同步名）；
    ///   - 已挂载：rootId 不同拒换根；name 非空且不同则行内改名（同步 nodes.name）；
    ///   - 显式 null 即"卸载"：有子节点时守卫拒删，空树连根清除。
    /// 与主写入在同一 SaveChanges 事务提交。
    /// </summary>
    private async Task ApplyPropertyTreeAsync(
        string entityId, AttributeDefinition def, object? value,
        List<AttributeAuditLog> audits,
        string changedBy, string? correlationId, DateTimeOffset now,
        CancellationToken ct)
    {
        var mapping = await _db.EavTreeRoots
            .FirstOrDefaultAsync(
                x => x.EntityId == entityId && x.AttributeId == def.AttributeId, ct);

        // ---- 卸载：删映射 + 空树连根清除 ----
        if (value is null)
        {
            if (mapping is null) return;

            var oldName = await _db.Nodes
                .Where(n => n.Id == mapping.Id)
                .Select(n => n.Name)
                .FirstOrDefaultAsync(ct);

            await GuardPropertyTreeDeleteAsync(def.AttributeName, mapping.Id, ct);
            await RemovePropertyTreeRootAsync(mapping, ct);
            audits.Add(CreateAudit(entityId, def,
                oldName, null, "Delete", changedBy, correlationId, now));
            return;
        }

        if (value is not PropertyTreeValue ptv)
            throw new InvalidOperationException("property_tree 值类型错误");

        var providedRootId = string.IsNullOrWhiteSpace(ptv.RootId) ? null : ptv.RootId.Trim();
        var providedName = string.IsNullOrWhiteSpace(ptv.Name) ? null : ptv.Name.Trim();

        // ---- 已挂载：换根拒绝；name 非空且不同则行内改名；否则幂等 ----
        if (mapping is not null)
        {
            if (providedRootId is not null && providedRootId != mapping.Id)
                throw new EavValidationException(new List<ValidationError>
                    { new(def.AttributeName, "属性树已挂载，不能更换根节点；请先卸载") });

            if (providedName is not null)
            {
                var node = await _db.Nodes
                    .FirstOrDefaultAsync(n => n.Id == mapping.Id, ct);
                if (node is not null && node.Name != providedName)
                {
                    audits.Add(CreateAudit(entityId, def,
                        node.Name, providedName, "Update", changedBy, correlationId, now));
                    node.Name = providedName;
                }
            }
            return;
        }

        // ---- 挂载：rootId 提供则挂已有树（同步名）；否则 name 必填建专属根 ----
        string rootId;
        string? rootName;
        if (providedRootId is not null)
        {
            var node = await _db.Nodes
                .FirstOrDefaultAsync(n => n.Id == providedRootId && n.HostType == "EavTree", ct);
            if (node is null)
                throw new EavValidationException(new List<ValidationError>
                    { new(def.AttributeName, "属性树根节点不存在") });

            rootId = providedRootId;
            if (providedName is not null && node.Name != providedName)
                node.Name = providedName;
            rootName = node.Name;
        }
        else
        {
            if (providedName is null)
                throw new EavValidationException(new List<ValidationError>
                    { new(def.AttributeName, "属性树名称不能为空") });

            rootId = Guid.NewGuid().ToString();
            rootName = providedName;

            _db.Nodes.Add(new Node { Id = rootId, HostType = "EavTree", Name = rootName });
            _db.EavTrees.Add(new EavTree
            {
                Id = rootId,
                ParentId = null,
                CanHaveChildren = true,
                HasChildren = false
            });
        }

        // binding_id 冗余列：非绑定宿主（无绑定行的 entityId）为 null
        var bindingId = await _db.InodeEntities
            .Where(x => x.EntityId == entityId)
            .Select(x => (string?)x.BindingId)
            .FirstOrDefaultAsync(ct);

        _db.EavTreeRoots.Add(new EavTreeRoot
        {
            Id = rootId,
            EntityId = entityId,
            AttributeId = def.AttributeId,
            BindingId = bindingId,
            CreatedAt = now
        });
        audits.Add(CreateAudit(entityId, def,
            null, rootName, "Insert", changedBy, correlationId, now));
    }

    /// <summary>卸载时连根清除：映射行 + 空树 rootNode（eav_trees / nodes 共享主键两行）。</summary>
    private async Task RemovePropertyTreeRootAsync(EavTreeRoot mapping, CancellationToken ct)
    {
        _db.EavTreeRoots.Remove(mapping);

        var root = await _db.EavTrees.FirstOrDefaultAsync(t => t.Id == mapping.Id, ct);
        if (root is not null) _db.EavTrees.Remove(root);

        var node = await _db.Nodes.FirstOrDefaultAsync(n => n.Id == mapping.Id, ct);
        if (node is not null) _db.Nodes.Remove(node);
    }

    /// <summary>
    /// property_tree 删除守卫：rootNode（eav_trees 根）有子节点时拒绝删除。
    /// </summary>
    private async Task GuardPropertyTreeDeleteAsync(
        string attributeName, string? rootId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rootId)) return;

        var hasChildren = await _db.EavTrees.AnyAsync(t => t.ParentId == rootId, ct);
        if (hasChildren)
            throw new EavValidationException(new List<ValidationError>
                { new(attributeName, "属性树存在子节点，不能删除；请先清空树内容") });
    }

    private void SetTypedValue(
        AttributeValue target, AttributeDefinition def, object? value)
    {
        if (value is null) return;

        switch (def.DataType)
        {
            case EavDataTypes.String:
                target.ValueString = value.ToString();
                break;
            case EavDataTypes.SingleChoice:
                target.ValueString = value.ToString();
                break;
            case EavDataTypes.OrgArchitecture:
                // 组织架构：ValueString 存部门树节点 Id（引用）
                target.ValueString = value.ToString();
                break;
            case EavDataTypes.Int:
            case EavDataTypes.Decimal:
            {
                var numericValue = UnwrapNumeric(value);
                if (numericValue is null)
                    throw new InvalidOperationException("数值格式错误");

                // ★ 方案A：int 恒 ValueInt；decimal 恒 ValueDecimal
                if (def.DataType == EavDataTypes.Int)
                    target.ValueInt = (long)numericValue.Value;
                else
                    target.ValueDecimal = numericValue.Value;
                break;
            }
            case EavDataTypes.Bool:
                target.ValueBool = Convert.ToBoolean(value);
                break;
            case EavDataTypes.Datetime:
                // Npgsql 写 timestamptz 只接受 offset=0(UTC) 的 DateTimeOffset；
                // 前端可能提交本地时区(如 +08:00)，这里统一归一化到 UTC，避免写库抛 ArgumentException。
                target.ValueDatetime = value is DateTimeOffset dto
                    ? dto.ToUniversalTime()
                    : DateTimeOffset.Parse(value.ToString()!,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                break;
            case EavDataTypes.Date:
                target.ValueDateOnly = value is DateOnly d
                    ? d
                    : DateOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture);
                break;
            case EavDataTypes.Time:
                target.ValueTime = value is TimeOnly t
                    ? t
                    : TimeOnly.Parse(value.ToString()!, CultureInfo.InvariantCulture);
                break;
            case EavDataTypes.Json:
                target.ValueJsonb = value is JsonDocument jd
                    ? jd
                    : JsonDocument.Parse(JsonSerializer.Serialize(value));
                break;

        }
    }

    private static void ClearValueColumns(AttributeValue v)
    {
        v.ValueString = null;
        v.ValueInt = null;
        v.ValueDecimal = null;
        v.ValueBool = null;
        v.ValueDatetime = null;
        v.ValueDateOnly = null;
        v.ValueTime = null;
        v.ValueJsonb = null;
    }

    private static decimal? UnwrapNumeric(object value)
    {
        return value switch
        {
            decimal d => d,
            int i => i,
            long l => l,
            double db => (decimal)db,
            string s when decimal.TryParse(s, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    private string? SerializeForAudit(AttributeValue v, AttributeDefinition def)
    {
        return def.DataType switch
        {
            EavDataTypes.String => v.ValueString,
            EavDataTypes.SingleChoice => FormatSingleChoice(v.ValueString, def),
            EavDataTypes.OrgArchitecture => v.ValueString,

            // ★ 方案A：int 恒读 ValueInt
            EavDataTypes.Int when v.ValueInt is { } i
                => i.ToString(CultureInfo.InvariantCulture),
            EavDataTypes.Int => null,

            EavDataTypes.Decimal when v.ValueDecimal is { } d
                => d.ToString(CultureInfo.InvariantCulture),
            EavDataTypes.Decimal => null,
            EavDataTypes.Bool => v.ValueBool?.ToString(),
            EavDataTypes.Datetime => v.ValueDatetime?.ToString("o"),
            EavDataTypes.Date => v.ValueDateOnly?.ToString("yyyy-MM-dd"),
            EavDataTypes.Time => v.ValueTime?.ToString("HH:mm:ss"),
            EavDataTypes.Json => v.ValueJsonb?.RootElement.GetRawText(),
            _ => null
        };
    }

    private string FormatSingleChoice(string? value, AttributeDefinition def)
    {
        if (value is null) return "";
        if (def.RefOptionSetId is not { } sid) return value;

        try
        {
            var item = _optionSetCache.GetSet(sid).Items
                .FirstOrDefault(i => i.Value == value);
            return item is null ? value : $"{value} ({item.Label})";
        }
        catch (KeyNotFoundException)
        {
            return value;
        }
    }

    private static AttributeAuditLog CreateAudit(
        string entityId, AttributeDefinition def,
        string? oldValue, string? newValue, string changeType,
        string changedBy, string? correlationId, DateTimeOffset now)
    {
        return new AttributeAuditLog
        {
            // AuditId 为空字符串 → 触发 DB DEFAULT gen_random_uuid()（HasSentinel 语义）
            EntityId = entityId,
            AttributeId = def.AttributeId,
            AttributeName = def.AttributeName,
            OldValue = oldValue,
            NewValue = newValue,
            ChangeType = changeType,
            ChangedBy = changedBy,
            ChangedAt = now,
            CorrelationId = correlationId
        };
    }

    /// <summary>删除实体（物理删除所有属性值 + 表格行，写审计）。</summary>
    public async Task<bool> DeleteEntityAsync(
        string entityId, string entityType,
        string changedBy, string? correlationId = null,
        CancellationToken ct = default)
    {
        var hasValues = await _db.AttributeValues
            .AnyAsync(v => v.EntityId == entityId, ct);

        var hasTreeRoots = await _db.EavTreeRoots
            .AnyAsync(x => x.EntityId == entityId, ct);

        if (!hasValues && !hasTreeRoots)
            return false;

        // 删除、审计与后续事件由请求级中间件纳入同一事务。
        {

            var now = DateTimeOffset.UtcNow;

            var values = await _db.AttributeValues
                .Where(v => v.EntityId == entityId)
                .ToListAsync(ct);

            if (values.Count > 0)
            {
                var definitions = _attrCache.GetDefinitions(entityType)
                    .ToDictionary(d => d.AttributeId);

                var audits = new List<AttributeAuditLog>(values.Count);
                foreach (var v in values)
                {
                    if (!definitions.TryGetValue(v.AttributeId, out var def)) continue;

                    audits.Add(new AttributeAuditLog
                    {
                        EntityId = entityId,
                        AttributeId = def.AttributeId,
                        AttributeName = def.AttributeName,
                        OldValue = SerializeForAudit(v, def),
                        NewValue = null,
                        ChangeType = "Delete",
                        ChangedBy = changedBy,
                        ChangedAt = now,
                        CorrelationId = correlationId
                    });
                }
                _db.AttributeAuditLogs.AddRange(audits);
            }

            _db.AttributeValues.RemoveRange(values);

            // property_tree：映射表 + 根节点级联清理（任一树有子节点则整单拒删）
            var treeRoots = await _db.EavTreeRoots
                .Where(x => x.EntityId == entityId)
                .ToListAsync(ct);
            if (treeRoots.Count > 0)
            {
                var ptDefs = _attrCache.GetDefinitions(entityType)
                    .ToDictionary(d => d.AttributeId);

                foreach (var m in treeRoots)
                {
                    ptDefs.TryGetValue(m.AttributeId, out var ptDef);
                    await GuardPropertyTreeDeleteAsync(
                        ptDef?.AttributeName ?? m.AttributeId, m.Id, ct);
                }

                var ptIds = treeRoots.Select(m => m.Id).ToList();
                var ptNames = await _db.Nodes
                    .Where(n => ptIds.Contains(n.Id))
                    .ToDictionaryAsync(n => n.Id, n => n.Name, ct);

                var ptAudits = new List<AttributeAuditLog>(treeRoots.Count);
                foreach (var m in treeRoots)
                {
                    await RemovePropertyTreeRootAsync(m, ct);
                    if (ptDefs.TryGetValue(m.AttributeId, out var ptDef))
                    {
                        ptAudits.Add(new AttributeAuditLog
                        {
                            EntityId = entityId,
                            AttributeId = ptDef.AttributeId,
                            AttributeName = ptDef.AttributeName,
                            OldValue = ptNames.GetValueOrDefault(m.Id) ?? m.Id,
                            NewValue = null,
                            ChangeType = "Delete",
                            ChangedBy = changedBy,
                            ChangedAt = now,
                            CorrelationId = correlationId
                        });
                    }
                }
                _db.AttributeAuditLogs.AddRange(ptAudits);
            }

            await _db.SaveChangesAsync(ct);
        }

        return true;
    }

    /// <summary>
    /// 批量删除多个实体（硬删除：属性值 + 表格行）。
    ///
    /// 语义：
    ///   - 请求的 ID 去重后处理
    ///   - 不存在的 ID 计入 NotFound（不报错）
    ///   - 单个事务内完成所有删除 + 审计
    ///   - 与 DeleteEntityAsync 共享"删除 = 删两张表 + 写审计"的策略
    /// </summary>
    public async Task<BatchDeleteResult> DeleteEntitiesAsync(
        IReadOnlyList<string> entityIds,
        string entityType,
        string changedBy,
        string? correlationId = null,
        CancellationToken ct = default)
    {
        if (entityIds.Count == 0)
            return new BatchDeleteResult(
                Array.Empty<string>(), Array.Empty<string>(), 0);

        var requested = entityIds.Distinct().ToList();

        // 存在性：任一表命中即认为存在
        var hasValues = await _db.AttributeValues
            .Where(v => requested.Contains(v.EntityId))
            .Select(v => v.EntityId)
            .Distinct()
            .ToListAsync(ct);

        var existingSet = hasValues.ToHashSet();
        var toDelete = requested.Where(id => existingSet.Contains(id)).ToList();
        var notFound = requested.Where(id => !existingSet.Contains(id)).ToList();

        if (toDelete.Count == 0)
            return new BatchDeleteResult(
                Array.Empty<string>(), notFound, 0);

        int totalAttributesDeleted = 0;

        // 批量删除、审计与后续事件由请求级中间件纳入同一事务。
        {
            var now = DateTimeOffset.UtcNow;

            // 1. 加载待删属性值（用于审计 + 计数）
            var values = await _db.AttributeValues
                .Where(v => toDelete.Contains(v.EntityId))
                .ToListAsync(ct);

            // 2. 写审计
            if (values.Count > 0)
            {
                var definitions = _attrCache.GetDefinitions(entityType)
                    .ToDictionary(d => d.AttributeId);

                var audits = new List<AttributeAuditLog>(values.Count);
                foreach (var v in values)
                {
                    if (!definitions.TryGetValue(v.AttributeId, out var def)) continue;
                    audits.Add(new AttributeAuditLog
                    {
                        EntityId = v.EntityId,
                        AttributeId = def.AttributeId,
                        AttributeName = def.AttributeName,
                        OldValue = SerializeForAudit(v, def),
                        NewValue = null,
                        ChangeType = "Delete",
                        ChangedBy = changedBy,
                        ChangedAt = now,
                        CorrelationId = correlationId
                    });
                }
                _db.AttributeAuditLogs.AddRange(audits);
            }

            totalAttributesDeleted = values.Count;

            // 3. 删除属性值
            _db.AttributeValues.RemoveRange(values);

            await _db.SaveChangesAsync(ct);
        }

        return new BatchDeleteResult(toDelete, notFound, totalAttributesDeleted);
    }
}

/// <summary>
/// 批量删除结果。
/// </summary>
public record BatchDeleteResult(
    IReadOnlyList<string> Deleted,
    IReadOnlyList<string> NotFound,
    int TotalAttributesDeleted);

/// <summary>
/// 并发冲突异常。EavWriteService.SaveAsync 在乐观锁检测失败时抛出。
/// EavController 捕获后返回 409 Conflict + 当前 UpdatedAt。
/// </summary>
public class EavConcurrencyException : Exception
{
    public DateTimeOffset ExpectedUpdatedAt { get; }
    public DateTimeOffset CurrentUpdatedAt { get; }

    public EavConcurrencyException(
        DateTimeOffset expectedUpdatedAt, DateTimeOffset currentUpdatedAt)
        : base("并发冲突：实体已被其他用户修改")
    {
        ExpectedUpdatedAt = expectedUpdatedAt;
        CurrentUpdatedAt = currentUpdatedAt;
    }
}

/// <summary>
/// 业务冲突异常（如关系端点冲突）。EavController 捕获后返回 409 Conflict。
/// </summary>
public class EavConflictException : Exception
{
    public EavConflictException(string message) : base(message) { }
}
