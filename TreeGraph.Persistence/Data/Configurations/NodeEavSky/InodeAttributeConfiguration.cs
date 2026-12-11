using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TreeGraph.Persistence.NodeEavSky.Entities;

namespace TreeGraph.Persistence.Data.Configurations.NodeEavSky;

public class InodeAttributeConfiguration : IEntityTypeConfiguration<InodeAttribute>
{
    public void Configure(EntityTypeBuilder<InodeAttribute> e)
    {
        e.ToTable("inode_attribute");

        e.HasKey(x => x.BindingId);

        e.Property(x => x.BindingId).HasColumnName("binding_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.InodeId).HasColumnName("inode_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.AttributeId).HasColumnName("attribute_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.EntityId).HasColumnName("entity_id")
            .HasMaxLength(36).IsRequired();
        e.Property(x => x.NameOverride).HasColumnName("name_override")
            .HasMaxLength(200);
        e.Property(x => x.DisplayOrder).HasColumnName("display_order");
        e.Property(x => x.AttachedAt).HasColumnName("attached_at");

        // 同一宿主同一属性只引用一次
        e.HasIndex(x => new { x.InodeId, x.AttributeId })
            .IsUnique()
            .HasDatabaseName("ux_inode_attribute_ref");

        // 一条属性值只属于一条引用
        e.HasIndex(x => x.EntityId)
            .IsUnique()
            .HasDatabaseName("ux_inode_attribute_entity");

        e.HasIndex(x => x.InodeId).HasDatabaseName("ix_inode_attribute_inode");

        // 属性定义被引用时禁止物理删除（与 EavMetadataController 的删除守卫一致）
        e.HasOne<AttributeDefinition>().WithMany()
            .HasForeignKey(x => x.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
