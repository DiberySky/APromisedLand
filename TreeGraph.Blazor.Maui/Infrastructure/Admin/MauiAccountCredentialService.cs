using System.Net.Http.Headers;
using System.Net.Http.Json;
using TreeGraph.Blazor.Infrastructure.Identity;
using TreeGraph.Blazor.Maui.Infrastructure.Identity;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// MAUI 端 <see cref="IAccountCredentialService"/>：用当前会话的 access token 调
/// Keycloak Account REST API 修改当前登录用户密码。
/// </summary>
public sealed class MauiAccountCredentialService(
    MauiOidcSession session,
    IHttpClientFactory httpClientFactory,
    MauiOidcOptions options) : IAccountCredentialService
{
    public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var token = await session.TryGetAccessTokenAsync(ct);
        if (string.IsNullOrEmpty(token))
            throw new InvalidOperationException("当前未登录，无法修改密码。");

        var client = httpClientFactory.CreateClient("oidc");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var endpoint = options.Authority.TrimEnd('/') + "/account/credentials/password";
        using var resp = await client.PutAsJsonAsync(
            endpoint,
            new { currentPassword, newPassword }, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var detail = await resp.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"修改失败（HTTP {(int)resp.StatusCode}）：{detail}");
        }
    }
}
