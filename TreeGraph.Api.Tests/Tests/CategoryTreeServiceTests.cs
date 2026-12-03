using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Auditing;
using TreeGraph.Persistence.Data;
using TreeGraph.Persistence.EdgeSky.Entities;
using TreeGraph.Persistence.NodeEavSky.Entities;
using TreeGraph.Api.Tests.Fixtures;
using TreeGraph.Api.TreeEavSky.Services;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky;
using TreeGraph.Shared.TreeEavSky.Entities;
using TreeGraph.Shared.TreeEavSky.Models;
using Xunit;

namespace TreeGraph.Api.Tests.Tests;

/// <summary>
/// CategoryTreeService 单元测试：EF Core InMemory 提供器，无需 Docker。
/// 每个用例使用独立数据库名（Guid），互不干扰；种子数据来自本文件 Fixture()。
///
/// 与 UnitTree 的差异：
/// - HasChildren / Parent 均为 [NotMapped]，不落库；
///   QueryNodesAsync 的 OnlyWithChildren 因引用未映射属性无法转译，用例固化为抛错。
/// - MoveNodeAsync 移动到非空父节点路径依赖 Npgsql 原生递归 SQL
///   （IsDescendantAsync），InMemory 不支持，该路径由集成测试覆盖。
/// </summary>
public class CategoryTreeServiceTests
{
    // 夹具中的已知节点（GUID 固定，见本文件 Fixture()）
    private const string RootId = "55705350-7071-43A4-AFAF-2F30B3CE2718";   // Sample Root
    private const string Sample1Id = "39EA6315-0A74-40F6-A096-8E15CCC98579"; // Sample 1
    private const string Sample2Id = "C8969ED0-C018-4FDC-AE55-C363BD95C853"; // Sample 2
    private const string Sample3Id = "27EE32B0-0F30-4331-AA85-61457B7A0912"; // Sample 3
    private const string Sample33Id = "1B16336D-FB7F-42AA-AFD2-F78388883336"; // Sample 3.3
    private const string Sample331Id = "35F02829-6490-467E-9D3E-C2EBF0EAA2B4"; // Sample 3.3.1

    /// <summary>测试夹具：Sample Root + Sample 1/2/3 及其子级，共 11 节点（含 1 归档节点 2.2）。</summary>
    private static List<CategoryTree> Fixture() => new()
    {
        new() { Id = "55705350-7071-43A4-AFAF-2F30B3CE2718", Name = "Sample Root", Description = "根分类示例", CanHaveChildren = true, IsArchived = false, SortOrder = 0, ParentId = null, HasChildren = true },
        new() { Id = "39EA6315-0A74-40F6-A096-8E15CCC98579", Name = "Sample 1", Description = "子分类 1", CanHaveChildren = true, IsArchived = false, SortOrder = 1, ParentId = "55705350-7071-43A4-AFAF-2F30B3CE2718", HasChildren = true },
        new() { Id = "C1EBEE10-97F6-44C8-9852-2F574515BF51", Name = "Sample 1.1", Description = "子分类 1.1", CanHaveChildren = false, IsArchived = false, SortOrder = 0, ParentId = "39EA6315-0A74-40F6-A096-8E15CCC98579", HasChildren = false },
        new() { Id = "C8969ED0-C018-4FDC-AE55-C363BD95C853", Name = "Sample 2", Description = "子分类 2", CanHaveChildren = true, IsArchived = false, SortOrder = 2, ParentId = "55705350-7071-43A4-AFAF-2F30B3CE2718", HasChildren = true },
        new() { Id = "ED0990CF-5BB7-4C36-A3BB-3AF606AD1974", Name = "Sample 2.1", Description = "子分类 2.1", CanHaveChildren = false, IsArchived = false, SortOrder = 0, ParentId = "C8969ED0-C018-4FDC-AE55-C363BD95C853", HasChildren = false },
        new() { Id = "975599CC-B967-4AD2-B4B8-9E00D889FB4D", Name = "Sample 2.2 [Archived]", Description = "子分类 2.2", CanHaveChildren = false, IsArchived = true, SortOrder = 1, ParentId = "C8969ED0-C018-4FDC-AE55-C363BD95C853", HasChildren = false },
        new() { Id = "27EE32B0-0F30-4331-AA85-61457B7A0912", Name = "Sample 3", Description = "子分类 3", CanHaveChildren = true, IsArchived = false, SortOrder = 3, ParentId = "55705350-7071-43A4-AFAF-2F30B3CE2718", HasChildren = true },
        new() { Id = "8E971C0E-B99A-4931-AFD6-46E44D6ECE5A", Name = "Sample 3.1", Description = "子分类 3.1", CanHaveChildren = false, IsArchived = false, SortOrder = 0, ParentId = "27EE32B0-0F30-4331-AA85-61457B7A0912", HasChildren = false },
        new() { Id = "5C30BACA-3C11-4677-8123-8EC2BE729667", Name = "Sample 3.2", Description = "子分类 3.2", CanHaveChildren = false, IsArchived = false, SortOrder = 1, ParentId = "27EE32B0-0F30-4331-AA85-61457B7A0912", HasChildren = false },
        new() { Id = "1B16336D-FB7F-42AA-AFD2-F78388883336", Name = "Sample 3.3", Description = "子分类 3.3", CanHaveChildren = true, IsArchived = false, SortOrder = 2, ParentId = "27EE32B0-0F30-4331-AA85-61457B7A0912", HasChildren = true },
        new() { Id = "35F02829-6490-467E-9D3E-C2EBF0EAA2B4", Name = "Sample 3.3.1", Description = "子分类 3.3.1", CanHaveChildren = false, IsArchived = false, SortOrder = 0, ParentId = "1B16336D-FB7F-42AA-AFD2-F78388883336", HasChildren = false },
    };

    /// <summary>与 Fixture() 同 Id 的 nodes 注册表种子行（host_type="CategoryTree"）。</summary>
    private static List<Node> FixtureNodes() => Fixture()
        .Select(c => new Node { Id = c.Id, HostType = "CategoryTree", Name = c.Name })
        .ToList();

    /// <summary>
    /// 测试专用 DbContext：忽略除 CategoryTree / Node / Edge / InodeEntity 外的全部实体
    /// （DbSet 约定会自动发现基类所有 DbSet，其中 JsonDocument 属性在 InMemory 下无法映射），
    /// 保留节点删除守卫所依赖的表配置与种子数据。
    /// </summary>
    private sealed class TestDbContext(DbContextOptions<TreeGraphDbContext> options)
        : TreeGraphDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder mb)
        {
            foreach (var entityType in mb.Model.GetEntityTypes()
                         .Where(t => t.ClrType != typeof(CategoryTree)
                                  && t.ClrType != typeof(Node)
                                  && t.ClrType != typeof(Edge)
                                  && t.ClrType != typeof(EdgeType)
                                  && t.ClrType != typeof(InodeEntity)
                                  && t.ClrType != typeof(DeleteAuditLog))
                         .ToList())
            {
                mb.Ignore(entityType.ClrType);
            }

            mb.Entity<Node>(e =>
            {
                e.HasKey(x => x.Id);
                e.HasData(FixtureNodes());
            });

            mb.Entity<CategoryTree>(e =>
            {
                e.HasKey(x => x.Id);
                e.HasOne(x => x.Node)
                    .WithOne()
                    .HasForeignKey<CategoryTree>(x => x.Id)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasData(Fixture());
            });

            // 节点删除守卫依赖：被边引用 / 仍有挂载实体数据 / 类型声明随宿主清理
            mb.Entity<Edge>(e => e.HasKey(x => new { x.EdgeType, x.SrcVid, x.Rank, x.DstVid }));
            // parent_of 派生边写入器依赖：边类型存在性检查（TreeParentEdgeWriter）
            mb.Entity<EdgeType>(e => e.HasKey(x => new { x.SpaceId, x.Name }));
            mb.Entity<InodeEntity>(e => e.HasKey(x => new { x.InodeId, x.EntityType }));
            // 基类 SaveChanges 会为被删除实体补写审计行（InMemory 需自生成主键）
            mb.Entity<DeleteAuditLog>(e =>
            {
                e.HasKey(x => x.AuditId);
                e.Property(x => x.AuditId)
                    .HasSentinel("")
                    .HasValueGenerator<InMemoryAuditIdGenerator>();
            });
        }
    }

    private static TreeGraphDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TreeGraphDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var context = new TestDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    private static CategoryTreeService CreateService(TreeGraphDbContext context) =>
        new(context, new NoopEventPublisher());

    // ========== 实体 ==========

    [Fact]
    public void Name_ReadsThroughNodeNavigation()
    {
        var node = new CategoryTree { Node = new Node { Name = "Sample 1" } };
        Assert.Equal("Sample 1", node.Name);
    }

    [Fact]
    public void Equals_ComparesById()
    {
        var a = new CategoryTree { Id = "x", Name = "A" };
        var b = new CategoryTree { Id = "x", Name = "B" };
        var c = new CategoryTree { Id = "y", Name = "A" };

        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a.Equals(c));
        Assert.False(a.Equals(null));
    }

    [Fact]
    public void SeedData_ContainsRootOnly()
    {
        var seed = CategoryTree.SeedData();
        var root = Assert.Single(seed);
        Assert.Equal("项目类型", root.Name);
        Assert.Null(root.ParentId);
        Assert.True(root.CanHaveChildren);
        Assert.False(root.HasChildren);
    }

    // ========== 查询 ==========

    [Fact]
    public async Task GetRootNodesAsync_ReturnsSeededRootWithChildren()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var roots = await service.GetRootNodesAsync();

        var root = Assert.Single(roots);
        Assert.Equal(RootId, root.Id);
        Assert.True(root.HasChildren);
        Assert.True(root.Expanded);
        Assert.Equal(3, root.Children!.Count);
    }

    [Fact]
    public async Task GetRootNodesAsync_WithRootId_ReturnsSingleNode()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var roots = await service.GetRootNodesAsync(Sample2Id);

        var node = Assert.Single(roots);
        Assert.Equal(Sample2Id, node.Id);
        Assert.True(node.HasChildren); // Sample 2 下挂 2.1 / 2.2
        Assert.Equal(2, node.Children!.Count);
    }

    [Fact]
    public async Task GetChildrenAsync_ReturnsOrderedChildrenWithParentSet()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var children = await service.GetChildrenAsync(RootId);

        Assert.Equal(3, children.Count); // Sample 1/2/3
        Assert.Equal([Sample1Id, Sample2Id, Sample3Id],
            children.Select(c => c.Id).ToArray());
        Assert.All(children, c =>
        {
            Assert.NotNull(c.Parent);
            Assert.Equal(RootId, c.Parent!.Id);
            Assert.True(c.HasChildren); // 三个分类均有子级
        });
    }

    [Fact]
    public async Task QueryNodesAsync_FiltersByParentId()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var result = await service.QueryNodesAsync(
            new TreeQueryParams { ParentId = Sample3Id, Page = 1, PageSize = 50 });

        Assert.Equal(3, result.Count); // Sample 3.1 / 3.2 / 3.3
    }

    [Fact]
    public async Task QueryNodesAsync_FiltersBySearchTerm()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        // 服务约定：ParentId 为 null 表示仅根节点；空串表示不过滤父级（全表搜索）
        var result = await service.QueryNodesAsync(
            new TreeQueryParams { ParentId = "", SearchTerm = "Sample 2", Page = 1, PageSize = 50 });

        Assert.Equal(3, result.Count); // Sample 2 / 2.1 / 2.2 [Archived]
    }

    [Fact]
    public async Task QueryNodesAsync_OnlyWithChildren_ThrowsNotTranslatable()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        // 既有行为固化：HasChildren 为 [NotMapped]，EF 无法转译为 SQL，
        // OnlyWithChildren 路径必然抛 InvalidOperationException（未修改服务）。
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.QueryNodesAsync(
                new TreeQueryParams { ParentId = "", OnlyWithChildren = true, Page = 1, PageSize = 50 }));
    }

    // ========== 创建 / 更新 / 删除 ==========

    [Fact]
    public async Task CreateNodeAsync_PersistsNode()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        // 注：TreeNodeDto.Id 默认为 string.Empty，服务按 IsNullOrEmpty 判空并生成新 GUID，故此处显式传 Id
        var newId = Guid.NewGuid().ToString();
        var created = await service.CreateNodeAsync(new TreeNodeDto<CategoryTree>
        {
            Id = newId,
            Text = "Sample 1.2",
            ParentId = Sample1Id,
            SortOrder = 1
        });

        Assert.Equal(newId, created.Id);
        Assert.Equal("Sample 1.2", created.Text);

        var entity = await db.CategoryTrees.FindAsync(newId);
        var nodeRow = await db.Nodes.FindAsync(newId);
        Assert.Equal("Sample 1.2", nodeRow!.Name);
        Assert.Equal(Sample1Id, entity!.ParentId);
        Assert.Equal(1, entity.SortOrder);
    }

    [Fact]
    public async Task UpdateNodeAsync_UpdatesNameAndSortOrder()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        await service.UpdateNodeAsync(new TreeNodeDto<CategoryTree>
        {
            Id = Sample1Id,
            Text = "Sample One",
            SortOrder = 99,
            ParentId = RootId
        });

        var entity = await db.CategoryTrees.FindAsync(Sample1Id);
        var nodeRow = await db.Nodes.FindAsync(Sample1Id);
        Assert.Equal("Sample One", nodeRow!.Name);
        Assert.Equal(99, entity!.SortOrder);
        Assert.Equal(RootId, entity.ParentId);
    }

    [Fact]
    public async Task UpdateNodeAsync_MissingNode_Throws()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.UpdateNodeAsync(new TreeNodeDto<CategoryTree> { Id = "not-exist", Text = "x" }));
    }

    [Fact]
    public async Task UpdateChildrenAsync_AppliesNewSortOrder()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        // 颠倒根节点三个子级的顺序：3 → 0、1 → 1、2 → 2
        await service.UpdateChildrenAsync(new TreeNodeDto<CategoryTree>
        {
            Id = RootId,
            Children =
            [
                new TreeNodeDto<CategoryTree> { Id = Sample3Id, SortOrder = 0 },
                new TreeNodeDto<CategoryTree> { Id = Sample1Id, SortOrder = 1 },
                new TreeNodeDto<CategoryTree> { Id = Sample2Id, SortOrder = 2 },
            ]
        });

        Assert.Equal(1, (await db.CategoryTrees.FindAsync(Sample1Id))!.SortOrder);
        Assert.Equal(2, (await db.CategoryTrees.FindAsync(Sample2Id))!.SortOrder);
        Assert.Equal(0, (await db.CategoryTrees.FindAsync(Sample3Id))!.SortOrder);
    }

    [Fact]
    public async Task DeleteNodeAsync_RemovesNode()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        Assert.True(await service.DeleteNodeAsync(Sample331Id));
        Assert.Null(await db.CategoryTrees.FindAsync(Sample331Id));
    }

    [Fact]
    public async Task DeleteNodeAsync_MissingNode_ReturnsFalse()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        Assert.False(await service.DeleteNodeAsync("not-exist"));
    }

    // ========== 移动（仅限根方向；非空父节点的防环走原生 SQL，见类注释） ==========

    [Fact]
    public async Task MoveNodeAsync_MissingNode_Throws()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.MoveNodeAsync("not-exist", null));
    }

    [Fact]
    public async Task MoveNodeAsync_ToRoot_UpdatesParentId()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        Assert.True(await service.MoveNodeAsync(Sample1Id, null));

        var moved = await db.CategoryTrees.FindAsync(Sample1Id);
        Assert.Null(moved!.ParentId);
    }

    // ========== 祖先链 ==========

    [Fact]
    public async Task GetAncestorPathAsync_ReturnsRootToNode()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var path = await service.GetAncestorPathAsync(Sample331Id);

        Assert.Equal([RootId, Sample3Id, Sample33Id, Sample331Id], path);
    }

    [Fact]
    public async Task GetAncestorPathAsyncAll_ReturnsSamePath()
    {
        await using var db = CreateContext();
        var service = CreateService(db);

        var path = await service.GetAncestorPathAsyncAll(Sample331Id);

        Assert.Equal([RootId, Sample3Id, Sample33Id, Sample331Id], path);
    }
}
