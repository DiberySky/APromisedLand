using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Persistence.Data.Configurations.NodeEavSky;

public class BindingPayloadConfiguration : IEntityTypeConfiguration<BindingPayload>
{
    public void Configure(EntityTypeBuilder<BindingPayload> e)
    {
        e.ToTable("binding_payload");
        e.HasKey(x => x.EntityId);
        e.Property(x => x.EntityId)
            .HasColumnName("entity_id").HasMaxLength(36).IsRequired();
        e.Property(x => x.PayloadJson)
            .HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        e.HasIndex(x => x.UpdatedAt)
            .HasDatabaseName("ix_binding_payload_updated");
    }
}