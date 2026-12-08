namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// 身份管理 API 客户端与平台 OIDC 会话之间的抽象：客户端不直接依赖 Wasm/Maui 的具体 session，
/// 只在收到 428（需要重新认证）时通过本接口触发 step-up 登录。access token 仍由各端的
/// Bearer HttpMessageHandler 负责附加，不在此接口暴露。
/// </summary>
public interface IAdminApiSession
{
    /// <param name="returnUrl">step-up 完成后应返回的相对路径。</param>
    /// <param name="forceReauthentication">是否强制重新认证（默认 true）。</param>
    Task BeginStepUpLoginAsync(string returnUrl, bool forceReauthentication = true);
}
