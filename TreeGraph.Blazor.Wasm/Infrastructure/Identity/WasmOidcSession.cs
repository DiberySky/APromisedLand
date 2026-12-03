using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using TreeGraph.Blazor.Configuration;

namespace TreeGraph.Blazor.Infrastructure.Identity;

public sealed class WasmOidcSession : IAsyncDisposable
{
    private readonly IJSRuntime _js;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WasmRuntimeConfig _config;
    private readonly NavigationManager _navigation;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly SemaphoreSlim _loginLock = new(1, 1);
    private readonly CancellationTokenSource _disposeCts = new();
    private IJSObjectReference? _module;
    private DotNetObjectReference<WasmOidcSession>? _selfReference;
    private BrowserTokenSet? _tokens;
    private bool _initialized;
    private bool _isSigningOut;

    /// <summary>会话过期跳转中：避免多个并发请求各自触发一次跳转。</summary>
    private bool _redirectingToLogin;

    public WasmOidcSession(IJSRuntime js, IHttpClientFactory httpClientFactory, WasmRuntimeConfig config, NavigationManager navigation)
    {
        _js = js;
        _httpClientFactory = httpClientFactory;
        _config = config;
        _navigation = navigation;
    }

    public event Action? AuthenticationChanged;
    public AuthenticationState CurrentAuthenticationState => new(_tokens?.Principal ?? new ClaimsPrincipal(new ClaimsIdentity()));
    public bool IsAuthenticated => _tokens?.Principal.Identity?.IsAuthenticated == true;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;
        var module = await GetModuleAsync();
        _selfReference = DotNetObjectReference.Create(this);
        try
        {
            await module.InvokeVoidAsync("watchLogout", _selfReference);
        }
        catch (JSException)
        {
            // 宿主未加载 OIDC JS 或已断开：忽略跨标签页登出监听
        }
        _ = RefreshLoopAsync(_disposeCts.Token);

        // 不再在此处自动跳转登录：未授权由 AuthorizeRouteView → RedirectToLogin → /login 页面处理，
        // 避免未登录访问 /login 时被立刻甩到 Keycloak。
    }

    public async Task BeginLoginAsync(string? returnUrl = null, bool forceReauthentication = false)
    {
        if (_isSigningOut) return;
        await _loginLock.WaitAsync();
        try
        {
            if (_isSigningOut) return;
            _redirectingToLogin = false;
            var module = await GetModuleAsync();
            // 不再因 hasPendingLogin 直接 return：pending 仅在回调成功或登出时清除，
            // 若跳转中断（Keycloak 重启、用户取消等）会残留在 sessionStorage，
            // 导致后续每次点击登录都被静默忽略（卡死）。beginLogin 会覆盖旧 pending，
            // 直接重发即可恢复；并发重复点击由 _loginLock 保护。
            var redirectUri = _navigation.BaseUri + "authentication/login-callback";
            await module.InvokeVoidAsync(
                "beginLogin",
                _config.Keycloak.Authority.TrimEnd('/'),
                _config.Keycloak.ClientId,
                redirectUri,
                NormalizeReturnUrl(returnUrl),
                forceReauthentication ? 0 : (int?)null);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException("无法发起登录：浏览器 JS 调用失败。", ex);
        }
        finally
        {
            _loginLock.Release();
        }
    }

    public async Task<string> CompleteLoginAsync()
    {
        var query = ParseQuery(_navigation.Uri);
        if (query.TryGetValue("error", out var error))
            throw new InvalidOperationException($"身份提供方拒绝登录：{error}");
        if (!query.TryGetValue("code", out var code) || !query.TryGetValue("state", out var state))
            throw new InvalidOperationException("OIDC 回调缺少 code 或 state。");

        var module = await GetModuleAsync();
        PendingOidcLogin? pending;
        try
        {
            pending = await module.InvokeAsync<PendingOidcLogin?>("consumeLoginTransaction", state);
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException("OIDC 回调处理失败：无法读取登录事务。", ex);
        }
        if (pending is null)
            throw new InvalidOperationException("OIDC state 校验失败或登录事务已失效。");
        var client = _httpClientFactory.CreateClient("oidc");
        var response = await client.PostAsync(
            TokenEndpoint(),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = _config.Keycloak.ClientId,
                ["code"] = code,
                ["code_verifier"] = pending.CodeVerifier,
                ["redirect_uri"] = _navigation.BaseUri + "authentication/login-callback"
            }));
        var tokens = await ReadTokenResponseAsync(response);
        ApplyTokens(tokens, pending.Nonce, requireIdentityToken: true);
        return NormalizeReturnUrl(pending.ReturnUrl);
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (_tokens is { } current && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            return current.AccessToken;
        return await RefreshAsync(cancellationToken);
    }

    public async Task<string?> GetAccessTokenAfterUnauthorizedAsync(string failedToken, CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is { } current
                && current.AccessToken != failedToken
                && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return current.AccessToken;
            var refreshed = await RefreshCoreAsync(cancellationToken);
            if (refreshed is null) RedirectToLogin();
            return refreshed;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public async Task SignOutAsync()
    {
        if (_isSigningOut) return;
        _isSigningOut = true;
        try
        {
            var idToken = _tokens?.IdToken;
            var module = await GetModuleAsync();
            ClearLocalSession();
            await module.InvokeVoidAsync("broadcastLogout");
            await module.InvokeVoidAsync(
                "endLogout",
                _config.Keycloak.Authority.TrimEnd('/'),
                idToken,
                _navigation.BaseUri);
        }
        catch
        {
            _isSigningOut = false;
            throw;
        }
    }

    [JSInvokable]
    public Task OnRemoteLogout()
    {
        _isSigningOut = true;
        ClearLocalSession();
        _navigation.NavigateTo("/");
        return Task.CompletedTask;
    }

    private async Task<string> RefreshAsync(CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is { } current && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return current.AccessToken;
            var token = await RefreshCoreAsync(cancellationToken);
            if (token is null)
            {
                RedirectToLogin();
                throw new InvalidOperationException("登录会话已过期，请重新登录。");
            }
            return token;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>会话无法续期：清理本地会话并直接跳转到登录页（带上当前页面作为返回地址）。</summary>
    private void RedirectToLogin()
    {
        if (_isSigningOut || _redirectingToLogin) return;

        ClearLocalSession();

        var relative = "/" + _navigation.ToBaseRelativePath(_navigation.Uri);
        if (relative.StartsWith("/login", StringComparison.OrdinalIgnoreCase)) return;

        _redirectingToLogin = true;
        _navigation.NavigateTo($"/login?returnUrl={Uri.EscapeDataString(relative)}");
    }

    private async Task<string?> RefreshCoreAsync(CancellationToken cancellationToken)
    {
        var refreshToken = _tokens?.RefreshToken;
        if (string.IsNullOrEmpty(refreshToken)) return null;
        var client = _httpClientFactory.CreateClient("oidc");
        using var response = await client.PostAsync(
            TokenEndpoint(),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = _config.Keycloak.ClientId,
                ["refresh_token"] = refreshToken
            }), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            ClearLocalSession();
            return null;
        }
        var tokens = await response.Content.ReadFromJsonAsync<OidcTokenResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("令牌刷新响应为空。");
        ApplyTokens(tokens, expectedNonce: null, requireIdentityToken: false);
        return _tokens?.AccessToken;
    }

    private void ApplyTokens(OidcTokenResponse response, string? expectedNonce, bool requireIdentityToken)
    {
        if (string.IsNullOrWhiteSpace(response.AccessToken)
            || !string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("令牌端点未返回 Bearer access token。");
        var idToken = response.IdToken ?? _tokens?.IdToken;
        if (idToken is null && requireIdentityToken)
            throw new InvalidOperationException("令牌端点未返回 id token。");
        if (idToken is null) throw new InvalidOperationException("当前会话缺少 id token。");
        if (expectedNonce is not null)
        {
            var principal = BrowserJwt.CreatePrincipal(idToken, response.AccessToken, _config.Keycloak.Authority, _config.Keycloak.ClientId, expectedNonce);
            _tokens = new BrowserTokenSet(
                response.AccessToken,
                response.RefreshToken ?? _tokens?.RefreshToken,
                idToken,
                DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, response.ExpiresIn)),
                principal);
        }
        else
        {
            var principal = _tokens?.Principal
                ?? throw new InvalidOperationException("无法刷新未初始化的会话。");
            _tokens = new BrowserTokenSet(
                response.AccessToken,
                response.RefreshToken ?? _tokens?.RefreshToken,
                idToken,
                DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, response.ExpiresIn)),
                principal);
        }
        _redirectingToLogin = false;
        AuthenticationChanged?.Invoke();
    }

    private async Task RefreshLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (_tokens is null || _tokens.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1)) continue;
                _ = await RefreshAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException) { ClearLocalSession(); }
    }

    private void ClearLocalSession()
    {
        _tokens = null;
        AuthenticationChanged?.Invoke();
    }

    private async Task<IJSObjectReference> GetModuleAsync()
    {
        if (_module is not null) return _module;
        IJSObjectReference module;
        try
        {
            module = await _js.InvokeAsync<IJSObjectReference>("import", "./js/oidc.js");
        }
        catch (JSException ex)
        {
            throw new InvalidOperationException("无法加载 OIDC JavaScript 模块。", ex);
        }
        _module = module;
        return module;
    }

    private static async Task<OidcTokenResponse> ReadTokenResponseAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"令牌交换失败（HTTP {(int)response.StatusCode}）。");
        return await response.Content.ReadFromJsonAsync<OidcTokenResponse>()
            ?? throw new InvalidOperationException("令牌端点返回空响应。");
    }

    private string TokenEndpoint() => _config.Keycloak.Authority.TrimEnd('/') + "/protocol/openid-connect/token";

    private string LocalReturnUrl()
    {
        var relative = _navigation.ToBaseRelativePath(_navigation.Uri);
        return string.IsNullOrEmpty(relative) ? "/" : "/" + relative;
    }

    private static string NormalizeReturnUrl(string? returnUrl)
        => !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") ? returnUrl : "/";

    private static Dictionary<string, string> ParseQuery(string uri)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var question = uri.IndexOf('?');
        if (question < 0) return result;
        foreach (var pair in uri[(question + 1)..].Split('#')[0].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var key = Decode(separator < 0 ? pair : pair[..separator]);
            result[key] = Decode(separator < 0 ? string.Empty : pair[(separator + 1)..]);
        }
        return result;
        static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
    }

    public async ValueTask DisposeAsync()
    {
        await _disposeCts.CancelAsync();
        _disposeCts.Dispose();
        _selfReference?.Dispose();
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("unwatchLogout");
            }
            catch (JSException)
            {
                // 连接已断开：无需反注册
            }
            await _module.DisposeAsync();
        }
        _refreshLock.Dispose();
        _loginLock.Dispose();
    }
}
