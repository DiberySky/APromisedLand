using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.SpaceNodeSky.Entities;
using TreeGraph.Contracts.Messaging;
using TreeGraph.GraphSync;
using TreeGraph.GraphSync.SpaceNode;

namespace TreeGraph.SyncServices.GraphSync.SpaceNode;

/// <summary>
/// RabbitMQ 消费者：空间节点派生 Tag 的 schema 收敛（幂等）。
///
/// Version 三路比较（逐空间账本行）：
///   msg.Version &lt; 账本行 Version → stale 丢弃，不执行任何 DDL；
///   == → 按账本快照执行 CREATE/ALTER TAG；
///   &gt; → 事件超前于账本（乱序/丢事件），按 PG 当前态执行并告警。
/// Deleted：账本行已在发布前物理删除，事件携带 <see cref="SpaceNodeTagProjectionChangedEvent.DeletedTargets"/>
///   清单，逐空间执行 DROP TAG IF EXISTS（幂等，重复事件无害）。
/// DDL 只作用于账本受管 Tag，不碰系统 Tag 与未知 Tag。
/// </summary>
public sealed class SpaceNodeTagSyncConsumer
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SpaceNodeTagSyncConsumer> _logger;

    public SpaceNodeTagSyncConsumer(
        IServiceScopeFactory scopeFactory,
        ILogger<SpaceNodeTagSyncConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task Consume(SpaceNodeTagProjectionChangedEvent msg, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<GraphSchemaInitializer>();
        var client = scope.ServiceProvider.GetRequiredService<NebulaGraphClient>();

        await initializer.EnsureReadyAsync(ct);

        if (msg.Kind == SpaceNodeTagProjectionChangeKind.Deleted)
        {
            await ApplyDropAsync(client, msg, ct);
            return;
        }

        var db = scope.ServiceProvider.GetRequiredService<TreeGraphDbContext>();

        // Created/Altered：按账本行逐空间对齐（Version 三路比较防乱序）
        var query = db.TagProjections.AsNoTracking()
            .Where(p => p.SourceAttributeId == msg.SourceAttributeId);
        if (msg.SpaceId is not null)
            query = query.Where(p => p.SpaceId == msg.SpaceId);

        var rows = await query.ToListAsync(ct);
        if (rows.Count == 0)
        {
            _logger.LogInformation(
                "Tag 投影无匹配账本行（可能已收敛）：{Source} {Kind} v{Version}",
                msg.SourceAttributeId, msg.Kind, msg.Version);
            return;
        }

        foreach (var row in rows)
        {
            if (row.Version > msg.Version)
            {
                // stale：账本已更新到更高版本，对应事件会（或已）按最新态执行
                _logger.LogDebug(
                    "stale 事件跳过：{Tag}@{Space} 账本 v{Current} > 消息 v{Msg}",
                    row.TagName, row.SpaceId, row.Version, msg.Version);
                continue;
            }
            if (msg.Version > row.Version)
                _logger.LogWarning(
                    "事件超前于账本（{Tag}@{Space} 账本 v{Current} < 消息 v{Msg}），按 PG 当前态执行",
                    row.TagName, row.SpaceId, row.Version, msg.Version);

            var space = GraphNaming.ToNebulaSpace(row.SpaceId);
            await ApplyUpsertAsync(client, row, space, ct);
        }
    }

    /// <summary>Created/Altered：按账本快照对齐（CREATE → ADD 缺失列 / DROP 多余列）。</summary>
    private async Task ApplyUpsertAsync(
        NebulaGraphClient client, TagProjection row, string space, CancellationToken ct)
        => await SpaceNodeTagSchemaAligner.EnsureTagAsync(
            client, space, row.TagName,
            TagProjectionSchema.FromJson(row.SchemaSnapshot), _logger, ct);

    /// <summary>Deleted：按事件携带的目标清单逐空间 DROP TAG IF EXISTS（幂等）。</summary>
    private async Task ApplyDropAsync(
        NebulaGraphClient client, SpaceNodeTagProjectionChangedEvent msg, CancellationToken ct)
    {
        if (msg.DeletedTargets is null || msg.DeletedTargets.Count == 0)
        {
            _logger.LogWarning(
                "Deleted 事件未携带删除目标清单：来源={Source} v{Version}",
                msg.SourceAttributeId, msg.Version);
            return;
        }

        foreach (var target in msg.DeletedTargets)
        {
            var space = GraphNaming.ToNebulaSpace(target.SpaceId);
            await client.QueryAsync(space, SpaceNodeTagProjector.BuildDropTagNgql(target.TagName), ct);
            _logger.LogInformation("派生 Tag 已删除：{Space}.{Tag} v{Version}",
                space, target.TagName, msg.Version);
        }
    }
}
