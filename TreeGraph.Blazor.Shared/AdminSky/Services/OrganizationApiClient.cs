using System.Net.Http.Json;
using System.Text.Json;
using TreeGraph.Shared.AdminSky.Models;
using TreeGraph.Shared.NodeEavSky.Dtos;

namespace TreeGraph.Blazor.Shared.AdminSky.Services;

/// <summary>
/// 系统初始化 API 客户端（路由 /Organization），解析统一响应信封。
/// </summary>
public class OrganizationApiClient(HttpClient httpClient)
{
    public Task<OrganizationSetupDto> GetAsync(CancellationToken ct = default)
        => SendAsync(new HttpRequestMessage(HttpMethod.Get, "Organization"), ct);

    public Task<OrganizationSetupDto> UpdateAsync(OrganizationSetupDto input, CancellationToken ct = default)
        => SendAsync(new HttpRequestMessage(HttpMethod.Put, "Organization")
        {
            Content = JsonContent.Create(input)
        }, ct);

    private async Task<OrganizationSetupDto> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var response = await httpClient.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(await ReadErrorAsync(response, ct), null, response.StatusCode);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<OrganizationSetupDto>>(ct);
        if (envelope?.Success != true)
            throw new InvalidOperationException(envelope?.Message ?? "操作失败，未返回具体错误信息");

        return envelope.Data ?? new OrganizationSetupDto();
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var doc = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (doc.ValueKind == JsonValueKind.Object)
            {
                string? Get(string name) =>
                    doc.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                        ? v.GetString()
                        : null;

                var message = Get("error") ?? Get("Error") ?? Get("message") ?? Get("Message");
                if (!string.IsNullOrWhiteSpace(message)) return message;
            }
        }
        catch (JsonException)
        {
            // 非 JSON 错误体：回落到状态码
        }

        return $"请求失败: {(int)response.StatusCode} {response.ReasonPhrase}";
    }
}
