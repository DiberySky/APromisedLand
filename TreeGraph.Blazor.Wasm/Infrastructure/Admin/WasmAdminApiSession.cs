using TreeGraph.Blazor.Infrastructure.Identity;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// Wasm 端 <see cref="IAdminApiSession"/>：管理 API 返回 428（需要重新认证）时，
/// 委托 <see cref="WasmOidcSession"/> 发起 step-up 登录（Wasm 侧由 JS 模块内部完成跳转）。
/// </summary>
public sealed class WasmAdminApiSession(WasmOidcSession session) : IAdminApiSession
{
    public Task BeginStepUpLoginAsync(string returnUrl, bool forceReauthentication = true)
        => session.BeginLoginAsync(returnUrl, forceReauthentication);
}
