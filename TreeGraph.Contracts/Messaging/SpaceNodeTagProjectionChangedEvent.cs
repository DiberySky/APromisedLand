namespace TreeGraph.Contracts.Messaging;

/// <summary>
/// 空间节点派生 Tag 投影变更事件（NodeEavSky 组合属性元数据写路径发布，at-least-once）。
///
/// 契约：账本（tag_projections）先 Version++ 持久化（删除即物理移走账本行），再发本事件；
/// 消费者按 <see cref="Version"/> 三路比较 —— msg.Version &lt; 账本当前 → stale 丢弃不执行 DDL；
/// == → 执行 CREATE/ALTER TAG；&gt; → 按 PG 当前态执行并告警。
/// 删除（<see cref="SpaceNodeTagProjectionChangeKind.Deleted"/>）：账本行已在发布前物理删除，
/// 事件携带 <see cref="DeletedTargets"/> 清单，消费者逐空间执行 DROP TAG IF EXISTS（幂等）。
/// </summary>
public record SpaceNodeTagProjectionChangedEvent
{
    /// <summary>归属图空间（PG Space.Id）；null = 全空间（逐空间按账本收敛）。</summary>
    public string? SpaceId { get; init; }

    /// <summary>来源属性定义 ID（NodeEavSky AttributeDefinition）。</summary>
    public required string SourceAttributeId { get; init; }

    public required SpaceNodeTagProjectionChangeKind Kind { get; init; }

    /// <summary>账本版本号（发布时已持久化的最新 Version）。</summary>
    public required int Version { get; init; }

    /// <summary>
    /// 删除目标清单（仅 <see cref="SpaceNodeTagProjectionChangeKind.Deleted"/> 时填充）：
    /// 消费者据此逐空间 DROP TAG，无需回查已被物理删除的账本行。
    /// </summary>
    public IReadOnlyList<TagProjectionDeletionTarget>? DeletedTargets { get; init; }

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Deleted 事件携带的单个删除目标：某个空间内的某个受管 Tag。</summary>
public sealed record TagProjectionDeletionTarget(string SpaceId, string TagName);

public enum SpaceNodeTagProjectionChangeKind
{
    Created,
    Altered,
    Deleted
}
