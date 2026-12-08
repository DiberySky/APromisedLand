using System.Net.Http.Headers;
using System.Net.Http.Json;
using TreeGraph.Blazor.Configuration;
using TreeGraph.Blazor.Infrastructure.Identity;

namespace TreeGraph.Blazor.Infrastructure.Admin;

/// <summary>
/// Wasm 端 <see cref="IAccountCredentialService"/>：用当前会话的 access token 调
/// Keycloak Account REST API 修改当前登录用户密码（逻辑与原 ChangePasswordPage 一致）。
/// </summary>
public sealed class WasmAccountCredentialService(
    WasmOidcSession session,
    IHttpClientFactory httpClientFactory,
    WasmRuntimeConfig config) : IAccountCredentialService
{
    public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var token = await session.GetAccessTokenAsync(ct);
        var client = httpClientFactory.CreateClient("oidc");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var endpoint = config.Keycloak.Authority.TrimEnd('/') + "/account/credentials/password";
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
