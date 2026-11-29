using System.Security.Claims;
using TreeGraph.Blazor.Infrastructure.Identity;
using TreeGraph.Shared.Identity;
using TreeGraph.Shared.Identity.Admin;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// 从浏览器当前 OIDC 会话的 <see cref="ClaimsPrincipal"/> 构造 <see cref="AdminActor"/>，
/// 供客户端 UI 做权限可见性过滤（如下拉选项是否包含管理员角色）。
/// 写操作的真实鉴权始终由 IdentityAdmin.Api 从当前 JWT claims 重建，不会信任此处的值。
/// </summary>
public sealed class WasmAdminActorAccessor : IAdminActorAccessor
{
    private readonly WasmOidcSession _session;

    public WasmAdminActorAccessor(WasmOidcSession session) => _session = session;

    public AdminActor GetRequiredActor()
        => TryGetActor() ?? throw new InvalidOperationException("当前会话未认证，无法执行管理操作");

    public AdminActor? TryGetActor()
    {
        var user = _session.CurrentAuthenticationState.User;
        if (user?.Identity?.IsAuthenticated != true)
            return null;

        var sub = user.FindFirst(IdentityClaimTypes.Subject)?.Value;
        if (string.IsNullOrWhiteSpace(sub))
            return null;

        var username = user.FindFirst(IdentityClaimTypes.PreferredUsername)?.Value
                       ?? user.Identity?.Name
                       ?? sub;
        return new AdminActor(sub, username, user.GetRoles());
    }
}
