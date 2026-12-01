using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using TreeGraph.Persistence.Auditing;
using TreeGraph.Persistence.LineSky.Entities;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Persistence.SpaceNodeSky.Entities;
using TreeGraph.Persistence.SpaceSky.Entities;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Persistence.Data;

public class TreeGraphDbContext : DbContext
{
    public DbSet<EntityTypeDefinition> EntityTypes => Set<EntityTypeDefinition>();
    public DbSet<AttributeDefinition> AttributeCatalog => Set<AttributeDefinition>();
    public DbSet<AttributeValue> AttributeValues => Set<AttributeValue>();
    /// <summary>位置属性值（location 类型，独立坐标表）。</summary>
    public DbSet<LocationAttributeValue> LocationAttributeValues => Set<LocationAttributeValue>();
    public DbSet<CompositeTypeDefinition> CompositeTypes => Set<CompositeTypeDefinition>();
    public DbSet<CompositeFieldDefinition> CompositeFields => Set<CompositeFieldDefinition>();
    public DbSet<AttributeAuditLog> AttributeAuditLogs => Set<AttributeAuditLog>();
    /// <summary>通用删除审计（所有被跟踪的删除实体在提交前补写）。</summary>
    public DbSet<DeleteAuditLog> DeleteAuditLogs => Set<DeleteAuditLog>();
    public DbSet<OptionSet> OptionSets => Set<OptionSet>();
    public DbSet<OptionItem> OptionItems => Set<OptionItem>();
    public DbSet<CustomTableDefinition> CustomTables => Set<CustomTableDefinition>();
    public DbSet<CustomTableColumn> CustomTableColumns => Set<CustomTableColumn>();
    public DbSet<CustomTableRow> CustomTableRows => Set<CustomTableRow>();

    // iNode 关联（外挂表，不改动现有 EAV 表）
    public DbSet<InodeEntityType> InodeEntityTypes => Set<InodeEntityType>();
    public DbSet<InodeEntity> InodeEntities => Set<InodeEntity>();

    // TreeEavSky：计量单位树 / 分类树 / 知识树 / 空间树 / EAV 树 / 部门树
    public DbSet<UnitTree> UnitTrees => Set<UnitTree>();
    public DbSet<CategoryTree> CategoryTrees => Set<CategoryTree>();
    public DbSet<KnowledgeTree> KnowledgeTrees => Set<KnowledgeTree>();
    public DbSet<SpaceTree> SpaceTrees => Set<SpaceTree>();
    public DbSet<EavTree> EavTrees => Set<EavTree>();
    /// <summary>部门树（独立固定树，与空间无关，不入图/不入语义搜索）。</summary>
    public DbSet<DeptTree> DeptTrees => Set<DeptTree>();

    // NodeEavSky：property_tree 映射表（(EAV 实体, 属性) → 专属 eav_trees rootNode）
    public DbSet<EavTreeRoot> EavTreeRoots => Set<EavTreeRoot>();

    // 空间（独立简单实体）
    public DbSet<Space> Spaces => Set<Space>();

    // SpaceNodeSky：空间节点（归属空间）与组合属性派生的 Tag 投影账本
    public DbSet<SpaceNode> SpaceNodes => Set<SpaceNode>();
    public DbSet<TagProjection> TagProjections => Set<TagProjection>();

    // LineSky：线路（独立一等公民，实现 Inode；R7 起补注册 nodes，host_type='Line'）
    public DbSet<TreeGraph.Shared.LineSky.Entities.Line> Lines => Set<TreeGraph.Shared.LineSky.Entities.Line>();

    // LineSky：线路外部连接端子（R7 起 node_id FK 直指 nodes；结构段 = edges 表 line_segment）
    public DbSet<LineTerminal> LineTerminals => Set<LineTerminal>();

    // EdgeSky：边（NebulaGraph 对齐的顶级实体；EdgeType = 名称 + 属性 Schema，边实例 = 四元组）
    public DbSet<EdgeSky.Entities.EdgeType> EdgeTypes => Set<EdgeSky.Entities.EdgeType>();
    public DbSet<EdgeSky.Entities.EdgeTypeProp> EdgeTypeProps => Set<EdgeSky.Entities.EdgeTypeProp>();
    public DbSet<EdgeSky.Entities.Edge> Edges => Set<EdgeSky.Entities.Edge>();

    // NodeSky：通用节点（无归属一等公民；nodes 表一期为宿主主表，
    //   重构期兼作全系统节点身份注册表，specs/node-sky §8.2）
    public DbSet<TreeGraph.Shared.NodeSky.Entities.Node> Nodes => Set<TreeGraph.Shared.NodeSky.Entities.Node>();

    // 延迟解析：设计时工具用根容器创建 DbContext，不能在建构造期要求作用域服务。
    private readonly IServiceProvider? _services;

    public TreeGraphDbContext(
        DbContextOptions<TreeGraphDbContext> options,
        IServiceProvider? services = null) : base(options)
    {
        _services = services;
    }

    /// <summary>删除审计：提交前为所有被跟踪的删除实体补写审计行（与业务删除同事务）。</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AppendDeleteAudits();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AppendDeleteAudits();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AppendDeleteAudits()
    {
        var deleted = ChangeTracker.Entries()
            .Where(e => e.State == EntityState.Deleted && e.Entity is not DeleteAuditLog)
            .ToList();
        if (deleted.Count == 0) return;

        var audit = _services?.GetService(typeof(IDeleteAuditContext)) as IDeleteAuditContext;
        var actor = audit?.Actor;
        var clientIp = audit?.ClientIp;
        var requestPath = audit?.RequestPath;
        var traceId = audit?.TraceId;
        var deletedAt = DateTimeOffset.UtcNow;

        foreach (var entry in deleted)
        {
            DeleteAuditLogs.Add(new DeleteAuditLog
            {
                EntityType = entry.Metadata.ClrType.Name,
                EntityKey = BuildPrimaryKey(entry),
                DeletedBy = string.IsNullOrWhiteSpace(actor) ? "system" : actor,
                DeletedAt = deletedAt,
                ClientIp = clientIp,
                RequestPath = requestPath,
                TraceId = traceId,
            });
        }
    }

    private static string BuildPrimaryKey(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null) return string.Empty;

        var text = string.Join(",",
            key.Properties.Select(p => $"{p.Name}={entry.Property(p.Name).CurrentValue}"));
        return text.Length <= 990 ? text : text[..990];
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // 自动发现并注册本程序集中所有 IEntityTypeConfiguration<T> 实现
        // （Data/Configurations/{NodeEavSky,TreeEavSky,NodeSky,SpaceSky,SpaceNodeSky,LineSky,EdgeSky}/）
        mb.ApplyConfigurationsFromAssembly(typeof(TreeGraphDbContext).Assembly);
    }
}
