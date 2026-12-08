namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

/// <summary>交互式登录抽象：当前实现为应用内 WebView，返回回调 URI 的查询参数。</summary>
public interface IInteractiveBrowser
{
    /// <summary>打开授权页并等待回调，返回回调 URI 的查询参数（含 code / state / error）。</summary>
    Task<IReadOnlyDictionary<string, string>> AuthenticateAsync(
        Uri authorizeUri,
        Uri callbackUri,
        CancellationToken cancellationToken);

    /// <summary>在应用内结束身份提供方会话（清除 SSO Cookie），不跳转系统浏览器。</summary>
    Task EndSessionAsync(Uri logoutUri, CancellationToken cancellationToken);
}
