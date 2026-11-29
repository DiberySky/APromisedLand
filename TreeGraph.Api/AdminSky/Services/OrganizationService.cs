using Microsoft.EntityFrameworkCore;
using TreeGraph.Persistence.Data;
using TreeGraph.Shared.AdminSky.Models;
using TreeGraph.Shared.NodeSky.Entities;
using TreeGraph.Shared.TreeEavSky.Entities;

namespace TreeGraph.Api.AdminSky.Services;

/// <summary>
/// 系统初始化服务：企业名称 → 部门树唯一根节点（dept_trees + nodes）。
///
/// 空间保持独立：空间名称由「空间维护」界面单独管理，初始化不再读取或改写空间。
/// 幂等策略：只创建缺失的根，不覆盖已有名称。
/// </summary>
public class OrganizationService(TreeGraphDbContext db)
{
    public async Task<OrganizationSetupDto> GetAsync(CancellationToken ct = default)
    {
        var root = await db.DeptTrees
            .Include(x => x.Node)
            .FirstOrDefaultAsync(x => x.ParentId == null, ct);

        return new OrganizationSetupDto
        {
            EnterpriseName = root?.Name ?? "",
            DeptRootId = root?.Id,
            Initialized = root is not null
        };
    }

    /// <summary>应用企业名称。企业名称必填；仅维护部门树根，不触碰空间。</summary>
    public async Task<OrganizationSetupDto> ApplyAsync(OrganizationSetupDto input, CancellationToken ct = default)
    {
        var enterpriseName = input.EnterpriseName?.Trim();
        if (string.IsNullOrEmpty(enterpriseName))
            throw new InvalidOperationException("企业名称不能为空");

        await EnsureDeptRootAsync(enterpriseName, ct);

        await db.SaveChangesAsync(ct);

        return await GetAsync(ct);
    }

    private async Task EnsureDeptRootAsync(string enterpriseName, CancellationToken ct)
    {
        var root = await db.DeptTrees
            .Include(x => x.Node)
            .FirstOrDefaultAsync(x => x.ParentId == null, ct);

        if (root is null)
        {
            var rootId = Guid.NewGuid().ToString();
            db.Nodes.Add(new Node { Id = rootId, HostType = "DeptTree", Name = enterpriseName });
            db.DeptTrees.Add(new DeptTree
            {
                Id = rootId,
                ParentId = null,
                Description = enterpriseName,
                CanHaveChildren = true,
                SortOrder = 0,
                HasChildren = false
            });
            return;
        }

        // 已存在：仅当名称不同才改名（初始化页允许修正），并同步冗余描述列
        if (root.Node is not null && root.Node.Name != enterpriseName)
        {
            root.Node.Name = enterpriseName;
            root.Description = enterpriseName;
        }
    }
}
