using Microsoft.AspNetCore.Mvc;
using TreeGraph.Api.AdminSky.Services;
using TreeGraph.Shared.AdminSky.Models;
using TreeGraph.Shared.Identity;

namespace TreeGraph.Api.AdminSky.Controllers;

/// <summary>
/// 系统初始化 API：路由 /Organization。
/// 维护企业/项目名称并落地到部门树根与主空间。
/// </summary>
[ApiController]
[Route("[controller]")]
public class OrganizationController(OrganizationService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
        => Ok(await service.GetAsync(cancellationToken));

    [HttpPut]
    public async Task<IActionResult> Update(
        [FromBody] OrganizationSetupDto input,
        CancellationToken cancellationToken)
    {
        // 已登录时要求超级用户；当前阶段 Api 默认匿名可达（Identity:RequireAuthenticatedApi=false），
        // 匿名请求保持既有行为，权限主要由管理台页面策略约束。
        var user = HttpContext.User;
        if (user?.Identity?.IsAuthenticated == true && !user.IsInRole(IdentityRoles.Superuser))
            return Forbid();

        try
        {
            return Ok(await service.ApplyAsync(input, cancellationToken));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
