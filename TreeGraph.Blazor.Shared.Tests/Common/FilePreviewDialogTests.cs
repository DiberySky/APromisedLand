using System.Text;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Moq;
using MudBlazor.Services;
using TreeGraph.Blazor.Shared.Common;
using TreeGraph.Blazor.Shared.FileStorageSky.Services;
using TreeGraph.Shared.FileStorageSky.Contracts;
using Xunit;

namespace TreeGraph.Blazor.Shared.Tests.Common;

/// <summary>
/// 文件预览工作区路由页测试：直接以 DocId/Version 路由参数渲染，
/// 元数据由 IFileStorageClient 提供，与生产路由入口一致。
/// </summary>
public class FilePreviewDialogTests : BunitTestBase
{
    private readonly Mock<IFileStorageClient> _storage = new();

    public FilePreviewDialogTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServices();
        Services.AddSingleton(_storage.Object);
    }

    private Guid SetupMetadata(
        string docId,
        string fileName,
        string contentType,
        int version = 1,
        long size = 0)
    {
        var fileId = Guid.NewGuid();
        _storage.Setup(s => s.GetFileByDocIdAsync(docId, version, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FileMetadataDto
            {
                Id = fileId,
                DocId = docId,
                Version = version,
                FileName = fileName,
                ContentType = contentType,
                Size = size
            });
        return fileId;
    }

    private IRenderedComponent<FilePreviewDialog> OpenPage(string docId, int version = 1)
        => Render<FilePreviewDialog>(parameters => parameters
            .Add(p => p.DocId, docId)
            .Add(p => p.Version, version));

    private void SetupDownload(Guid fileId, byte[] bytes)
        => _storage.Setup(s => s.DownloadFileAsync(
                fileId, It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream?)new MemoryStream(bytes));

    [Fact]
    public void TextPreview_DownloadsAndDecodesUtf8_RendersPre()
    {
        var fileId = SetupMetadata("t1", "sample.cs", "text/plain");
        SetupDownload(fileId, Encoding.UTF8.GetBytes("using System;\npublic class Foo {}"));

        var page = OpenPage("t1");

        var content = page.Find(".tg-preview-body");
        Assert.Contains("using System;", content.TextContent);
        Assert.Contains("public class Foo", content.TextContent);
        Assert.DoesNotContain(JSInterop.Invocations,
            i => i.Identifier == "treegraphFile.createBlobUrl");
    }

    [Fact]
    public void ImagePreview_CreatesBlobUrl_WithBytesAndContentType()
    {
        var fileId = SetupMetadata("i1", "photo.png", "image/png");
        SetupDownload(fileId, [0x89, 0x50, 0x4E, 0x47]);
        JSInterop.Setup<string>("treegraphFile.createBlobUrl", _ => true)
            .SetResult("blob:http://host/img-1");

        OpenPage("i1");

        var invocation = Assert.Single(JSInterop.Invocations
            .Where(i => i.Identifier == "treegraphFile.createBlobUrl"));
        Assert.True(invocation.Arguments[0] is byte[] { Length: 4 });
        Assert.Equal("image/png", invocation.Arguments[1] as string);
    }

    [Fact]
    public void PdfPreview_CreatesBlobUrl_AndRendersIframe()
    {
        var fileId = SetupMetadata("p1", "doc.pdf", "application/pdf");
        SetupDownload(fileId, [0x25, 0x50, 0x44, 0x46]);
        JSInterop.Setup<string>("treegraphFile.createBlobUrl", _ => true)
            .SetResult("blob:http://host/pdf-1");

        var page = OpenPage("p1");

        Assert.Single(JSInterop.Invocations
            .Where(i => i.Identifier == "treegraphFile.createBlobUrl"));
        Assert.NotNull(page.WaitForElement(".tg-preview-body iframe"));
    }

    [Fact]
    public void TextPreview_WhenContentTypeMissing_FallsBackToFileExtension()
    {
        var fileId = SetupMetadata("f1", "script.js", "");
        SetupDownload(fileId, Encoding.UTF8.GetBytes("console.log('hi');"));

        var page = OpenPage("f1");

        Assert.Contains("console.log", page.Find(".tg-preview-body").TextContent);
        Assert.DoesNotContain(JSInterop.Invocations,
            i => i.Identifier == "treegraphFile.createBlobUrl");
    }

    [Fact]
    public void UnsupportedType_ShowsHint_WithoutDownloading()
    {
        SetupMetadata("u1", "data.xyz", "application/octet-stream");

        var page = OpenPage("u1");

        Assert.Contains("不支持内嵌预览", page.Find(".tg-preview-body").TextContent);
        _storage.Verify(s => s.GetFileByDocIdAsync("u1", 1, It.IsAny<CancellationToken>()),
            Times.Once);
        _storage.Verify(s => s.DownloadFileAsync(
                It.IsAny<Guid>(), It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void WhenMetadataMissing_ShowsFileNotFound()
    {
        _storage.Setup(s => s.GetFileByDocIdAsync("missing", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync((FileMetadataDto?)null);

        var page = OpenPage("missing");

        Assert.Contains("文件不存在", page.Find(".tg-preview-body").TextContent);
        _storage.Verify(s => s.DownloadFileAsync(
                It.IsAny<Guid>(), It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void WhenStreamIsNull_ShowsFileNotFound()
    {
        var fileId = SetupMetadata("d7", "noflow.pdf", "application/pdf");
        _storage.Setup(s => s.DownloadFileAsync(
                fileId, It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Stream?)null);

        var page = OpenPage("d7");

        Assert.Contains("文件不存在", page.Find(".tg-preview-body").TextContent);
    }

    [Fact]
    public void WhenStorageThrows_ShowsPreviewError_AndMessage()
    {
        _storage.Setup(s => s.GetFileByDocIdAsync("boom", 1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("connection reset"));

        var page = OpenPage("boom");

        var content = page.Find(".tg-preview-body").TextContent;
        Assert.Contains("预览失败", content);
        Assert.Contains("connection reset", content);
    }

    [Fact]
    public async Task DownloadButton_CallsStorageThenJs()
    {
        var fileId = SetupMetadata("down-doc", "to-download.bin", "application/octet-stream");
        SetupDownload(fileId, [1, 2, 3]);
        JSInterop.SetupVoid("treegraphFile.downloadFromStream", _ => true);

        var page = OpenPage("down-doc");
        var download = Assert.Single(page.FindAll("button"), b => b.TextContent.Contains("下载"));
        await page.InvokeAsync(() => download.Click());

        _storage.Verify(s => s.DownloadFileAsync(
            fileId, null, null, It.IsAny<CancellationToken>()), Times.Once);
        var invocation = Assert.Single(JSInterop.Invocations
            .Where(i => i.Identifier == "treegraphFile.downloadFromStream"));
        Assert.Equal("to-download.bin", invocation.Arguments[0] as string);
        Assert.IsType<DotNetStreamReference>(invocation.Arguments[1]);
    }

    [Fact]
    public async Task Dispose_WhenBlobUrlCreated_RevokesIt()
    {
        var fileId = SetupMetadata("disp", "a.png", "image/png");
        SetupDownload(fileId, [0x89, 0x50]);
        JSInterop.Setup<string>("treegraphFile.createBlobUrl", _ => true)
            .SetResult("blob:http://host/life");
        JSInterop.SetupVoid("URL.revokeObjectURL", It.IsAny<string>());

        var page = OpenPage("disp");
        page.WaitForElement(".tg-preview-body img");
        await page.Instance.DisposeAsync();

        var invocation = Assert.Single(JSInterop.Invocations
            .Where(i => i.Identifier == "URL.revokeObjectURL"));
        Assert.Equal("blob:http://host/life", invocation.Arguments[0] as string);
    }

    [Fact]
    public void Title_IncludesFileName()
    {
        SetupMetadata("any", "合同.pdf", "application/pdf");

        var page = OpenPage("any");

        var title = page.Find(".mud-appbar").TextContent;
        Assert.Contains("预览", title);
        Assert.Contains("合同.pdf", title);
    }

    [Fact]
    public void JsonExtension_AsOctetStreamContentType_PreviewsAsText()
    {
        var fileId = SetupMetadata("j1", "data.json", "application/octet-stream");
        SetupDownload(fileId, Encoding.UTF8.GetBytes("{\"name\":\"测试\",\"v\":1}"));

        var page = OpenPage("j1");

        Assert.Contains("\"name\"", page.Find(".tg-preview-body").TextContent);
        Assert.DoesNotContain(JSInterop.Invocations,
            i => i.Identifier == "treegraphFile.createBlobUrl");
    }

    [Fact]
    public void MissingRouteParameters_ShowsError_WithoutStorageAccess()
    {
        var page = OpenPage("", 0);

        Assert.Contains("缺少文件参数", page.Find(".tg-preview-body").TextContent);
        _storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("https://evil.example")]
    public void ExternalBackUrl_FallsBackToLocalDefault(string backUrl)
    {
        SetupMetadata("safe-back", "data.xyz", "application/octet-stream");

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("back", backUrl));
        var page = Render<FilePreviewDialog>(parameters => parameters
            .Add(p => p.DocId, "safe-back")
            .Add(p => p.Version, 1));
        var shell = page.FindComponent<TreeGraph.Blazor.Shared.Dialogs.DialogShell>();

        Assert.Equal("/inodes", shell.Instance.BackPage);
    }
}
