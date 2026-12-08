using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

/// <summary>
/// MAUI 端 Keycloak 会话（公共客户端 + Authorization Code + PKCE）。
/// 登录由应用内 WebView 承载 Keycloak 页并经自定义 scheme 回调，不跳转系统浏览器；
/// 令牌持久化到 SecureStorage，刷新策略与 WASM 侧保持一致。
/// </summary>
public sealed class MauiOidcSession
{
    private const string AccessTokenKey = "treegraph.oidc.access_token";
    private const string RefreshTokenKey = "treegraph.oidc.refresh_token";
    private const string IdTokenKey = "treegraph.oidc.id_token";
    private const string ExpiresAtKey = "treegraph.oidc.expires_at";

    private static readonly AuthenticationState AnonymousState =
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly IInteractiveBrowser _browser;
    private readonly ISecureStorage _storage;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly MauiOidcOptions _options;
    private readonly ILogger<MauiOidcSession> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private MauiTokenSet? _tokens;
    private bool _initialized;

    public MauiOidcSession(
        IInteractiveBrowser browser,
        ISecureStorage storage,
        IHttpClientFactory httpClientFactory,
        MauiOidcOptions options,
        ILogger<MauiOidcSession> logger)
    {
        _browser = browser;
        _storage = storage;
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
    }

    public event Action? AuthenticationChanged;

    public AuthenticationState CurrentAuthenticationState =>
        _tokens is null ? AnonymousState : new AuthenticationState(_tokens.Principal);

    public bool IsAuthenticated => _tokens?.Principal.Identity?.IsAuthenticated == true;

    /// <summary>应用内 WebView 统一使用自定义 scheme 回调（已在 Keycloak 登记）。</summary>
    public string RedirectUri => _options.MobileRedirectUri;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            var access = await _storage.GetAsync(AccessTokenKey);
            var idToken = await _storage.GetAsync(IdTokenKey);
            var refresh = await _storage.GetAsync(RefreshTokenKey);
            var expiresAtRaw = await _storage.GetAsync(ExpiresAtKey);

            if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(idToken))
                return;

            var expiresAt = DateTimeOffset.TryParse(expiresAtRaw, out var parsed)
                ? parsed
                : DateTimeOffset.MinValue;

            if (expiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                _tokens = new MauiTokenSet(
                    access, refresh, idToken, expiresAt,
                    MauiJwt.CreatePrincipal(idToken, access, _options.Authority, _options.ClientId, expectedNonce: null));
                return;
            }

            if (string.IsNullOrEmpty(refresh))
            {
                ClearStorage();
                return;
            }

            // access/id token 已过期：先用 refresh_token 续期（续期失败再清空）
            _tokens = new MauiTokenSet(access, refresh, idToken, expiresAt,
                new ClaimsPrincipal(new ClaimsIdentity()));
            var refreshed = await RefreshCoreAsync(CancellationToken.None);
            if (refreshed is null)
                ClearLocalSession();
            else
                await PersistAsync();
        }
        catch (Exception ex)
        {
            // 本地令牌损坏或校验失败：清理后按未登录处理
            _logger.LogWarning(ex, "恢复本地登录会话失败，已清除本地令牌。");
            ClearLocalSession();
            ClearStorage();
        }
    }

    /// <summary>发起交互式登录，返回登录前的页面地址（returnUrl）。</summary>
    public async Task<string> LoginAsync(
        string? returnUrl = null,
        bool forceReauthentication = false,
        CancellationToken cancellationToken = default)
    {
        await _loginLock.WaitAsync(cancellationToken);
        try
        {
            var state = RandomToken(32);
            var nonce = RandomToken(32);
            var codeVerifier = RandomToken(64);
            var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
            var redirectUri = RedirectUri;

            var authorizeUri = new Uri(BuildAuthorizeUrl(
                state, nonce, codeChallenge, redirectUri, forceReauthentication));

            var callback = await _browser.AuthenticateAsync(
                authorizeUri, new Uri(redirectUri), cancellationToken);

            if (callback.TryGetValue("error", out var error))
                throw new InvalidOperationException($"身份提供方拒绝登录：{error}");
            if (!callback.TryGetValue("state", out var returnedState)
                || !string.Equals(returnedState, state, StringComparison.Ordinal))
                throw new InvalidOperationException("OIDC state 校验失败。");
            if (!callback.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
                throw new InvalidOperationException("OIDC 回调缺少 code。");

            var tokens = await ExchangeCodeAsync(code, codeVerifier, redirectUri, cancellationToken);
            ApplyTokens(tokens, nonce, requireIdentityToken: true);
            await PersistAsync();
            return NormalizeReturnUrl(returnUrl);
        }
        finally
        {
            _loginLock.Release();
        }
    }

    /// <summary>
    /// 退出登录。<paramref name="endKeycloakSession"/> 为 true 时在应用内结束 Keycloak 会话并清除
    /// WebView Cookie，避免下次登录因记住的登录状态直接进入。
    /// </summary>
    public async Task SignOutAsync(
        bool endKeycloakSession = false,
        CancellationToken cancellationToken = default)
    {
        var idToken = _tokens?.IdToken;
        ClearLocalSession();
        ClearStorage();

        if (!endKeycloakSession || string.IsNullOrEmpty(idToken))
            return;

        var logoutUri = new Uri(
            $"{TrimAuthority()}/protocol/openid-connect/logout?id_token_hint={Uri.EscapeDataString(idToken)}");
        await _browser.EndSessionAsync(logoutUri, cancellationToken);
    }

    /// <summary>未登录时返回 null，供 Bearer 处理器按匿名请求放行。</summary>
    public async Task<string?> TryGetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (_tokens is null)
            return null;
        if (_tokens.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            return _tokens.AccessToken;
        return await RefreshAsync(cancellationToken);
    }

    public async Task<string?> GetAccessTokenAfterUnauthorizedAsync(
        string failedToken,
        CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is { } current
                && current.AccessToken != failedToken
                && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return current.AccessToken;

            var refreshed = await RefreshCoreAsync(cancellationToken);
            if (refreshed is not null)
                await PersistAsync();
            return refreshed;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is { } current && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return current.AccessToken;

            var refreshed = await RefreshCoreAsync(cancellationToken);
            if (refreshed is null)
                return null;

            await PersistAsync();
            return refreshed;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<string?> RefreshCoreAsync(CancellationToken cancellationToken)
    {
        var refreshToken = _tokens?.RefreshToken;
        if (string.IsNullOrEmpty(refreshToken))
            return null;

        try
        {
            var client = _httpClientFactory.CreateClient("oidc");
            using var response = await client.PostAsync(
                TokenEndpoint(),
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "refresh_token",
                    ["client_id"] = _options.ClientId,
                    ["refresh_token"] = refreshToken
                }),
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogInformation("刷新令牌失败：HTTP {Status}", (int)response.StatusCode);
                return null;
            }

            var tokens = await response.Content.ReadFromJsonAsync<OidcTokenResponse>(cancellationToken: cancellationToken);
            if (tokens is null)
                return null;

            ApplyTokens(tokens, expectedNonce: null, requireIdentityToken: false);
            return _tokens?.AccessToken;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "刷新令牌异常。");
            return null;
        }
    }

    private async Task<OidcTokenResponse> ExchangeCodeAsync(
        string code,
        string codeVerifier,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("oidc");
        using var response = await client.PostAsync(
            TokenEndpoint(),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = _options.ClientId,
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["redirect_uri"] = redirectUri
            }),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"令牌交换失败（HTTP {(int)response.StatusCode}）。");

        return await response.Content.ReadFromJsonAsync<OidcTokenResponse>(cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException("令牌端点返回空响应。");
    }

    private void ApplyTokens(OidcTokenResponse response, string? expectedNonce, bool requireIdentityToken)
    {
        if (string.IsNullOrWhiteSpace(response.AccessToken)
            || !string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("令牌端点未返回 Bearer access token。");

        var idToken = response.IdToken ?? _tokens?.IdToken;
        if (idToken is null && requireIdentityToken)
            throw new InvalidOperationException("令牌端点未返回 id token。");
        if (idToken is null)
            throw new InvalidOperationException("当前会话缺少 id token。");

        // 刷新时沿用原 principal（保留角色声明）；恢复过期会话时原 principal 为空身份，需重建。
        var principal = expectedNonce is not null
            ? MauiJwt.CreatePrincipal(idToken, response.AccessToken, _options.Authority, _options.ClientId, expectedNonce)
            : _tokens?.Principal.Identity?.IsAuthenticated == true
                ? _tokens.Principal
                : MauiJwt.CreatePrincipal(idToken, response.AccessToken, _options.Authority, _options.ClientId, expectedNonce: null);

        _tokens = new MauiTokenSet(
            response.AccessToken,
            response.RefreshToken ?? _tokens?.RefreshToken,
            idToken,
            DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, response.ExpiresIn)),
            principal);

        AuthenticationChanged?.Invoke();
    }

    private async Task PersistAsync()
    {
        if (_tokens is null)
            return;

        await _storage.SetAsync(AccessTokenKey, _tokens.AccessToken);
        await _storage.SetAsync(IdTokenKey, _tokens.IdToken ?? string.Empty);
        await _storage.SetAsync(ExpiresAtKey, _tokens.AccessTokenExpiresAt.ToString("O"));

        if (!string.IsNullOrEmpty(_tokens.RefreshToken))
            await _storage.SetAsync(RefreshTokenKey, _tokens.RefreshToken);
    }

    private void ClearStorage()
    {
        _storage.Remove(AccessTokenKey);
        _storage.Remove(IdTokenKey);
        _storage.Remove(RefreshTokenKey);
        _storage.Remove(ExpiresAtKey);
    }

    private void ClearLocalSession()
    {
        _tokens = null;
        AuthenticationChanged?.Invoke();
    }

    private string BuildAuthorizeUrl(
        string state,
        string nonce,
        string codeChallenge,
        string redirectUri,
        bool forceReauthentication)
    {
        var query = new StringBuilder()
            .Append("client_id=").Append(Uri.EscapeDataString(_options.ClientId))
            .Append("&redirect_uri=").Append(Uri.EscapeDataString(redirectUri))
            .Append("&response_type=code")
            .Append("&scope=").Append(Uri.EscapeDataString("openid profile email"))
            .Append("&state=").Append(Uri.EscapeDataString(state))
            .Append("&nonce=").Append(Uri.EscapeDataString(nonce))
            .Append("&code_challenge=").Append(Uri.EscapeDataString(codeChallenge))
            .Append("&code_challenge_method=S256");

        if (forceReauthentication)
            query.Append("&max_age=0");

        return $"{TrimAuthority()}/protocol/openid-connect/auth?{query}";
    }

    private string TokenEndpoint() => $"{TrimAuthority()}/protocol/openid-connect/token";

    private string TrimAuthority() => _options.Authority.TrimEnd('/');

    private static string NormalizeReturnUrl(string? returnUrl)
        => !string.IsNullOrWhiteSpace(returnUrl)
           && returnUrl.StartsWith('/')
           && !returnUrl.StartsWith("//")
            ? returnUrl
            : "/";

    private static string RandomToken(int byteCount)
        => Base64Url(RandomNumberGenerator.GetBytes(byteCount));

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
}
