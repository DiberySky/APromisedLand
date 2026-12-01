using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Persistence.Auditing;

namespace TreeGraph.Persistence.Data.Configurations.Auditing;

public class DeleteAuditLogConfiguration : IEntityTypeConfiguration<DeleteAuditLog>
{
    public void Configure(EntityTypeBuilder<DeleteAuditLog> e)
    {
        // 审计只增不减，普通表 + 时间/类型索引即可。
        e.ToTable("delete_audit_log");
        e.HasKey(x => x.AuditId);
        e.Property(x => x.AuditId)
            .HasColumnName("audit_id")
            .HasMaxLength(36).IsRequired()
            .HasDefaultValueSql("gen_random_uuid()::text")
            .HasSentinel("");
        e.Property(x => x.EntityType).HasColumnName("entity_type").HasMaxLength(128).IsRequired();
        e.Property(x => x.EntityKey).HasColumnName("entity_key").HasMaxLength(1000).IsRequired();
        e.Property(x => x.DeletedBy).HasColumnName("deleted_by").HasMaxLength(200).IsRequired();
        e.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        e.Property(x => x.ClientIp).HasColumnName("client_ip").HasMaxLength(50);
        e.Property(x => x.RequestPath).HasColumnName("request_path").HasMaxLength(500);
        e.Property(x => x.TraceId).HasColumnName("trace_id").HasMaxLength(100);

        e.HasIndex(x => x.DeletedAt)
            .HasDatabaseName("ix_delete_audit_time")
            .IsDescending();
        e.HasIndex(x => new { x.EntityType, x.DeletedAt })
            .HasDatabaseName("ix_delete_audit_entity")
            .IsDescending(false, true);
    }
}
