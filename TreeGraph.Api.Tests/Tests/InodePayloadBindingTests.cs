using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TreeGraph.Api.Tests.Fixtures;
using TreeGraph.Shared.NodeEavSky.Dtos;
using Xunit;

namespace TreeGraph.Api.Tests.Tests;

/// <summary>
/// 文件 / 定位实体绑定：数据存 binding_payload，不走 attribute_values。
/// </summary>
public class InodePayloadBindingTests : IntegrationTestBase
{
    private const string FileType = "FilePayloadTest";
    private const string LocationType = "LocationPayloadTest";

    public InodePayloadBindingTests(EavApiFactory factory) : base(factory) { }

    private async Task EnsureTypeAsync(string entityType, string displayName, string kind)
    {
        var resp = await Client.PostAsJsonAsync("/api/eav/entity-types", new
        {
            entityType,
            displayName,
            kind
        });
        if (resp.StatusCode != HttpStatusCode.Conflict)
            resp.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task FileBinding_PutAndGet_RoundTripsPayload()
    {
        await EnsureTypeAsync(FileType, "文件测试", "file");
        var inodeId = Guid.NewGuid().ToString("D");
        var (bindingId, _) = await CreateInodeBindingAsync(inodeId, FileType, "附件");

        var put = await Client.PutAsJsonAsync(
            InodeBindingUrl(inodeId, bindingId),
            new Dictionary<string, object?>
            {
                ["files"] = new object[]
                {
                    new
                    {
                        docId = "doc-1",
                        fileName = "a.txt",
                        contentType = "text/plain",
                        size = 12,
                        sha256 = "hash",
                        version = 1,
                        status = "active"
                    }
                }
            });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

        var dto = await Client.GetEavAsync<InodeBindingDetailDto>(
            InodeBindingUrl(inodeId, bindingId));
        Assert.NotNull(dto);
        Assert.Equal("file", dto!.Kind);
        Assert.True(dto.Properties.TryGetValue("files", out var files));
        Assert.Equal(JsonValueKind.Array, files.ValueKind);
        Assert.Equal(1, files.GetArrayLength());
        Assert.Equal("doc-1", files[0].GetProperty("docId").GetString());

        // PATCH 空数组清空文件列表
        var patch = await Client.PatchAsJsonAsync(
            InodeBindingUrl(inodeId, bindingId),
            new Dictionary<string, object?> { ["files"] = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.NoContent, patch.StatusCode);

        var cleared = await Client.GetEavAsync<InodeBindingDetailDto>(
            InodeBindingUrl(inodeId, bindingId));
        Assert.True(cleared!.Properties.TryGetValue("files", out var empty));
        Assert.Equal(JsonValueKind.Array, empty.ValueKind);
        Assert.Equal(0, empty.GetArrayLength());
    }

    [Fact]
    public async Task LocationBinding_PutAndGet_RoundTripsPayload()
    {
        await EnsureTypeAsync(LocationType, "定位测试", "location");
        var inodeId = Guid.NewGuid().ToString("D");
        var (bindingId, _) = await CreateInodeBindingAsync(inodeId, LocationType, "位置");

        var put = await Client.PutAsJsonAsync(
            InodeBindingUrl(inodeId, bindingId),
            new Dictionary<string, object?>
            {
                ["location"] = new
                {
                    latitude = 30.5,
                    longitude = 114.3,
                    label = "武汉",
                    address = "湖北省武汉市",
                    coordinateSystem = "gcj02"
                }
            });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

        var dto = await Client.GetEavAsync<InodeBindingDetailDto>(
            InodeBindingUrl(inodeId, bindingId));
        Assert.NotNull(dto);
        Assert.Equal("location", dto!.Kind);
        Assert.True(dto.Properties.TryGetValue("location", out var loc));
        Assert.Equal(30.5, loc.GetProperty("latitude").GetDouble());
        Assert.Equal("武汉", loc.GetProperty("label").GetString());
    }

    // ============================================================
    // 文件类型约束：类型上配置 → 绑定带出规则 → 服务端写入校验
    // ============================================================

    private const string FileRuleType = "FileRulePayloadTest";

    private async Task EnsureFileRuleTypeAsync()
    {
        var resp = await Client.PostAsJsonAsync("/api/eav/entity-types", new
        {
            entityType = FileRuleType,
            displayName = "文件约束测试",
            kind = "file",
            validationRule = new
            {
                fileCategory = "custom",
                allowedExtensions = new[] { "pdf" },
                maxSizeBytes = 1024
            }
        });
        if (resp.StatusCode != HttpStatusCode.Conflict)
            resp.EnsureSuccessStatusCode();
    }

    private static Dictionary<string, object?> FilePayload(
        params (string FileName, long Size)[] files)
        => new()
        {
            ["files"] = files.Select(f => (object)new
            {
                docId = "doc-" + Guid.NewGuid().ToString("N"),
                fileName = f.FileName,
                contentType = "application/octet-stream",
                size = f.Size,
                sha256 = "hash",
                version = 1,
                status = "active"
            }).ToArray()
        };

    [Fact]
    public async Task FileType_Rule_RoundTripsAndRejectsViolations()
    {
        await EnsureFileRuleTypeAsync();

        // 类型详情返回约束
        var types = await Client.GetEavAsync<List<EntityTypeDetailDto>>(
            "/api/eav/entity-types/details");
        var type = types!.Single(t => t.EntityType == FileRuleType);
        Assert.NotNull(type.ValidationRule);
        Assert.Equal(1024, type.ValidationRule!.Value
            .GetProperty("maxSizeBytes").GetInt64());

        var inodeId = Guid.NewGuid().ToString("D");
        var (bindingId, _) = await CreateInodeBindingAsync(inodeId, FileRuleType, "附件");
        var url = InodeBindingUrl(inodeId, bindingId);

        // 绑定详情同时带出约束（前端据此生成 accept / 提示）
        var detail = await Client.GetEavAsync<InodeBindingDetailDto>(url);
        Assert.NotNull(detail!.ValidationRule);

        // 扩展名不允许 → 400
        var wrongExt = await Client.PutAsJsonAsync(url, FilePayload(("a.txt", 10)));
        Assert.Equal(HttpStatusCode.BadRequest, wrongExt.StatusCode);

        // 体积超限 → 400
        var tooLarge = await Client.PutAsJsonAsync(url, FilePayload(("a.pdf", 2048)));
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);

        // 符合约束 → 204
        var ok = await Client.PutAsJsonAsync(url, FilePayload(("a.pdf", 1024)));
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
    }

    [Fact]
    public async Task FileBinding_MultipleFiles_RoundTripsInOrder_AndValidatesEachItem()
    {
        await EnsureFileRuleTypeAsync();

        var inodeId = Guid.NewGuid().ToString("D");
        var (bindingId, _) = await CreateInodeBindingAsync(inodeId, FileRuleType, "附件");
        var url = InodeBindingUrl(inodeId, bindingId);

        // 两个文件都合规 → 204，按列表顺序返回
        var ok = await Client.PutAsJsonAsync(url,
            FilePayload(("a.pdf", 10), ("b.pdf", 20)));
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);

        var dto = await Client.GetEavAsync<InodeBindingDetailDto>(url);
        var files = dto!.Properties["files"];
        Assert.Equal(2, files.GetArrayLength());
        Assert.Equal("a.pdf", files[0].GetProperty("fileName").GetString());
        Assert.Equal("b.pdf", files[1].GetProperty("fileName").GetString());

        // 第二项违规 → 400，错误定位到 files[1]
        var bad = await Client.PutAsJsonAsync(url,
            FilePayload(("a.pdf", 10), ("b.txt", 20)));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("files[1]", await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FileType_UpdateRule_ThenClear()
    {
        const string typeName = "FileRuleUpdateTest";
        var create = await Client.PostAsJsonAsync("/api/eav/entity-types", new
        {
            entityType = typeName,
            displayName = "文件约束更新",
            kind = "file"
        });
        create.EnsureSuccessStatusCode();

        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var typeId = created.GetProperty("data").GetProperty("entityTypeId").GetString();

        // 写入规则
        var put = await Client.PutAsJsonAsync($"/api/eav/entity-types/{typeId}", new
        {
            validationRule = new { fileCategory = "image", maxSizeBytes = 2048 }
        });
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);

        var afterSet = await Client.GetEavAsync<EntityTypeDetailDto>(
            $"/api/eav/entity-types/{typeId}");
        Assert.Equal("image", afterSet!.ValidationRule!.Value
            .GetProperty("fileCategory").GetString());

        // 置空规则
        var clear = await Client.PutAsJsonAsync($"/api/eav/entity-types/{typeId}", new
        {
            validationRule = (object?)null
        });
        Assert.Equal(HttpStatusCode.NoContent, clear.StatusCode);

        var afterClear = await Client.GetEavAsync<EntityTypeDetailDto>(
            $"/api/eav/entity-types/{typeId}");
        Assert.Null(afterClear!.ValidationRule);
    }
}