using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using TreeGraph.Shared.Identity;

namespace TreeGraph.Blazor.Maui.Infrastructure.Identity;

public sealed class OidcTokenResponse
{
    [JsonPropertyName("access_token")] public string AccessToken { get; init; } = string.Empty;
    [JsonPropertyName("refresh_token")] public string? RefreshToken { get; init; }
    [JsonPropertyName("id_token")] public string? IdToken { get; init; }
    [JsonPropertyName("token_type")] public string? TokenType { get; init; }
    [JsonPropertyName("expires_in")] public int ExpiresIn { get; init; }
}

internal sealed record MauiTokenSet(
    string AccessToken,
    string? RefreshToken,
    string? IdToken,
    DateTimeOffset AccessTokenExpiresAt,
    ClaimsPrincipal Principal);

/// <summary>
/// 与 WASM 侧 BrowserJwt 等价的 JWT 解析/校验：
/// id token 校验 iss/aud/exp（登录时额外校验 nonce），roles 取自 realm_access.roles。
/// </summary>
internal static class MauiJwt
{
    public static ClaimsPrincipal CreatePrincipal(
        string idToken,
        string accessToken,
        string authority,
        string clientId,
        string? expectedNonce)
    {
        var identityPayload = ReadPayload(idToken);
        ValidateIdentityToken(identityPayload, authority, clientId, expectedNonce);
        var accessPayload = ReadPayload(accessToken);
        var claims = new List<Claim>();
        AddClaims(claims, identityPayload);
        AddClaims(claims, accessPayload);
        return new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            authenticationType: "Keycloak OIDC",
            nameType: IdentityClaimTypes.PreferredUsername,
            roleType: IdentityClaimTypes.Roles));
    }

    private static void ValidateIdentityToken(JsonElement payload, string authority, string clientId, string? expectedNonce)
    {
        if (expectedNonce is not null)
        {
            if (!payload.TryGetProperty("nonce", out var nonceElement)
                || !string.Equals(nonceElement.GetString(), expectedNonce, StringComparison.Ordinal))
                throw new InvalidOperationException("OIDC nonce 校验失败。");
        }

        if (!payload.TryGetProperty("iss", out var issuer)
            || !string.Equals(issuer.GetString()?.TrimEnd('/'), authority.TrimEnd('/'), StringComparison.Ordinal))
            throw new InvalidOperationException("OIDC issuer 校验失败。");

        var validAudience = payload.TryGetProperty("aud", out var audience)
            && (audience.ValueKind == JsonValueKind.String
                ? audience.GetString() == clientId
                : audience.ValueKind == JsonValueKind.Array
                  && audience.EnumerateArray().Any(x => x.GetString() == clientId));
        if (!validAudience
            && (!payload.TryGetProperty("azp", out var azp) || azp.GetString() != clientId))
            throw new InvalidOperationException("OIDC audience 校验失败。");

        if (!payload.TryGetProperty("exp", out var exp) || !exp.TryGetInt64(out var seconds)
            || DateTimeOffset.FromUnixTimeSeconds(seconds) <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("OIDC 身份令牌已过期或缺少 exp。");
    }

    private static void AddClaims(List<Claim> claims, JsonElement payload)
    {
        if (payload.TryGetProperty("realm_access", out var realmAccess)
            && realmAccess.ValueKind == JsonValueKind.Object
            && realmAccess.TryGetProperty("roles", out var realmRoles))
            AddClaimValues(claims, IdentityClaimTypes.Roles, realmRoles);

        foreach (var property in payload.EnumerateObject())
        {
            if (property.NameEquals("realm_access")) continue;
            AddClaimValues(claims, property.Name, property.Value);
        }
    }

    private static void AddClaimValues(List<Claim> claims, string type, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                AddClaimValues(claims, type, item);
            return;
        }
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.Object) return;
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        if (!string.IsNullOrEmpty(text)
            && !claims.Any(c => c.Type == type && c.Value == text))
            claims.Add(new Claim(type, text));
    }

    private static JsonElement ReadPayload(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) throw new InvalidOperationException("OIDC 返回了非 JWT 令牌。");
        var base64 = parts[1].Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + ((4 - base64.Length % 4) % 4), '=');
        using var document = JsonDocument.Parse(Convert.FromBase64String(base64));
        return document.RootElement.Clone();
    }
}
