using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Persistence.Data.Configurations.NodeEavSky;

public class EntityTypeDefinitionConfiguration : IEntityTypeConfiguration<EntityTypeDefinition>
{
    public void Configure(EntityTypeBuilder<EntityTypeDefinition> e)
    {
        e.ToTable("entity_type_catalog");
        e.HasKey(x => x.EntityTypeId);
        e.Property(x => x.EntityTypeId)
            .HasColumnName("entity_type_id")
            .HasMaxLength(36).IsRequired()
            .HasDefaultValueSql("gen_random_uuid()::text")
            .HasSentinel("");
        e.Property(x => x.EntityType)
            .HasColumnName("entity_type")
            .HasMaxLength(100).IsRequired();
        e.Property(x => x.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(200).IsRequired();
        e.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(1000);
        e.Property(x => x.Kind)
            .HasColumnName("kind")
            .HasMaxLength(20).IsRequired()
            .HasDefaultValue("manual");
        e.Property(x => x.IsRecordTable).HasColumnName("is_record_table");
        e.Property(x => x.HasTimeColumn).HasColumnName("has_time_column");
        e.Property(x => x.ValidationRule).HasColumnName("validation_rule").HasColumnType("jsonb");
        e.Property(x => x.DisplayOrder).HasColumnName("display_order");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        e.HasIndex(x => x.EntityType)
            .IsUnique()
            .HasDatabaseName("uq_entity_type");
    }
}
