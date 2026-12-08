namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

/// <summary>MAUI 端 Keycloak 公共客户端配置（Authorization Code + PKCE）。</summary>
public sealed class MauiOidcOptions
{
    /// <summary>realm 地址（外部可达，含 <c>/realms/{realm}</c>）。</summary>
    public string Authority { get; init; } = "http://localhost:8323/realms/apromisedland";

    /// <summary>Keycloak 公共客户端 ID。</summary>
    public string ClientId { get; init; } = "treegraph-maui";

    /// <summary>应用内 WebView 回调（自定义 scheme，需在 Keycloak 登记）。</summary>
    public string MobileRedirectUri { get; init; } = "treegraph://callback";
}
