using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Persistence.Data.Configurations.TreeEavSky;

public class SpecModelTreeConfiguration : IEntityTypeConfiguration<SpecModelTree>
{
    public void Configure(EntityTypeBuilder<SpecModelTree> e)
    {
        e.ToTable("spec_model_trees");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").HasMaxLength(36);
        e.Property(x => x.ParentId).HasColumnName("parent_id").HasMaxLength(36);
        e.Property(x => x.Description).HasColumnName("description").HasMaxLength(1000);
        e.Property(x => x.CanHaveChildren).HasColumnName("can_have_children");
        e.Property(x => x.SortOrder).HasColumnName("sort_order");
        e.Property(x => x.HasChildren).HasColumnName("has_children");

        e.HasOne(x => x.Parent)
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // 共享主键：宿主 Id 即 nodes.id，名称唯一真源在 nodes
        e.HasOne(x => x.Node)
            .WithOne()
            .HasForeignKey<SpecModelTree>(x => x.Id)
            .OnDelete(DeleteBehavior.Restrict);

        e.HasIndex(x => x.ParentId).HasDatabaseName("ix_spec_model_trees_parent");
    }
}
