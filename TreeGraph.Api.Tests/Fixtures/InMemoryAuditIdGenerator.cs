using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace TreeGraph.Api.Tests.Fixtures;

/// <summary>
/// InMemory 提供器不支持数据库默认值：为删除审计行生成唯一 audit_id，
/// 对应生产库的 gen_random_uuid()::text。
/// </summary>
public sealed class InMemoryAuditIdGenerator : ValueGenerator<string>
{
    public override bool GeneratesTemporaryValues => false;

    public override string Next(EntityEntry entry) => Guid.NewGuid().ToString("D");
}