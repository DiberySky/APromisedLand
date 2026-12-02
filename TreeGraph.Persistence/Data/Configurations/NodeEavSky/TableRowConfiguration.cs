using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Persistence.Data.Configurations.NodeEavSky;

public class TableRowConfiguration : IEntityTypeConfiguration<TableRow>
{
    public void Configure(EntityTypeBuilder<TableRow> e)
    {
        e.ToTable("table_row");

        e.HasKey(x => x.RowEntityId);

        e.Property(x => x.RowEntityId).HasColumnName("row_entity_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.TableEntityId).HasColumnName("table_entity_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.DisplayOrder).HasColumnName("display_order");
        e.Property(x => x.CreatedAt).HasColumnName("created_at");

        // 同表内按显示顺序取行
        e.HasIndex(x => new { x.TableEntityId, x.DisplayOrder })
            .HasDatabaseName("ix_table_row_table_order");
    }
}