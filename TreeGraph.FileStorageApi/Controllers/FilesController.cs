using TreeGraph.FileStorageApi.Files;
using TreeGraph.FileStorageApi.Storage;
using TreeGraph.Shared.FileStorageSky.Contracts;   // ★ DTO 已迁移到 Shared
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using System.Diagnostics;                    // ★ 新增

namespace TreeGraph.FileStorageApi.Controllers;

[ApiController]
[Route("[controller]")]
[Produces("application/json")]
public sealed class FilesController(IFileMetadataService files) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<FileMetadataDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<FileMetadataDto>>> List(
        [FromQuery] int skip = 0, [FromQuery] int take = 50,
        CancellationToken ct = default)
        => Ok(await files.ListAsync(skip, take, ct));

    [HttpGet("by-host")]
    [ProducesResponseType(typeof(IReadOnlyList<FileMetadataDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<FileMetadataDto>>> ListByHost(
        [FromQuery] string hostType, [FromQuery] string hostId,
        [FromQuery] int skip = 0, [FromQuery] int take = 50,
        CancellationToken ct = default)
        => Ok(await files.ListByHostAsync(hostType, hostId, skip, take, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(FileMetadataDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FileMetadataDto>> GetById(Guid id, CancellationToken ct)
    {
        var dto = await files.GetByIdAsync(id, ct);
        return dto is null ? NotFound() : Ok(dto);
    }

    [HttpGet("by-doc/{docId}")]
    [ProducesResponseType(typeof(FileMetadataDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FileMetadataDto>> GetByDocId(
        string docId, [FromQuery] int? version = null, CancellationToken ct = default)
    {
        var dto = await files.GetByDocIdAsync(docId, version, ct);
        return dto is null ? NotFound() : Ok(dto);
    }

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    [HttpGet("{id:guid}/download")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status206PartialContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status416RangeNotSatisfiable)]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var head = await files.GetByIdAsync(id, ct);
        if (head is null) return NotFound();

        long? start = null, end = null;
        var isRangeRequest = false;
        var range = Request.Headers.Range.FirstOrDefault();

        if (!string.IsNullOrEmpty(range) && range.StartsWith("bytes="))
        {
            var spec = range["bytes=".Length..];

            if (spec.Contains(','))
                return await FullDownloadAsync(id, ct);

            var parts = spec.Split('-');
            if (parts.Length == 2)
            {
                if (long.TryParse(parts[0], out var s))
                {
                    if (s >= head.Size)
                    {
                        Response.Headers.ContentRange = $"bytes */{head.Size}";
                        return StatusCode(StatusCodes.Status416RangeNotSatisfiable);
                    }

                    start = s;

                    if (long.TryParse(parts[1], out var e))
                    {
                        if (e < s)
                        {
                            Response.Headers.ContentRange = $"bytes */{head.Size}";
                            return StatusCode(StatusCodes.Status416RangeNotSatisfiable);
                        }
                        end = Math.Min(e, head.Size - 1);
                    }
                    isRangeRequest = true;
                }
                else if (long.TryParse(parts[1], out var suffixLen) && suffixLen > 0)
                {
                    if (head.Size == 0)
                    {
                        Response.Headers.ContentRange = "bytes */0";
                        return StatusCode(StatusCodes.Status416RangeNotSatisfiable);
                    }

                    start = Math.Max(0, head.Size - suffixLen);
                    end = head.Size - 1;
                    isRangeRequest = true;
                }
            }
        }

        DownloadResult? result;
        try
        {
            result = await files.DownloadAsync(id, start, end, ct);
        }
        catch (RangeNotSatisfiableException ex)
        {
            Response.Headers.ContentRange =
                ex.ContentRange ?? $"bytes */{head.Size}";
            return StatusCode(StatusCodes.Status416RangeNotSatisfiable);
        }

        if (result is null) return NotFound();

        var contentType = string.IsNullOrWhiteSpace(result.Metadata.ContentType)
            ? "application/octet-stream"
            : result.Metadata.ContentType;

        if (!isRangeRequest)
            return File(result.Content, contentType, result.Metadata.FileName);

        var actualStart = start ?? 0;
        var actualEnd = end ?? result.Metadata.Size - 1;
        var total = result.Metadata.Size;
        var length = actualEnd - actualStart + 1;

        Response.StatusCode = StatusCodes.Status206PartialContent;
        Response.ContentType = contentType;
        Response.ContentLength = length;
        Response.Headers.ContentRange = $"bytes {actualStart}-{actualEnd}/{total}";
        Response.Headers.AcceptRanges = "bytes";

        if (!string.IsNullOrEmpty(result.Metadata.FileName))
        {
            var cd = new ContentDispositionHeaderValue("attachment");
            cd.SetHttpFileName(result.Metadata.FileName);
            Response.Headers.ContentDisposition = cd.ToString();
        }

        await using (result.Content)
        {
            await result.Content.CopyToAsync(Response.Body, ct);
        }

        return new EmptyResult();
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        => await files.DeleteAsync(id, ct) ? NoContent() : NotFound();

    /// <summary>
    /// 按 docId + 可选 version 删除。version 为空时删该 docId 最新版本。
    /// 供 EAV file 属性级联删除调用——EAV 的 value_file_meta 里直接带 docId/version。
    /// </summary>
    [HttpDelete("by-doc/{docId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteByDocId(
        string docId, [FromQuery] int? version = null, CancellationToken ct = default)
        => await files.DeleteByDocIdAsync(docId, version, ct) ? NoContent() : NotFound();

    /// <summary>
    /// 列出所有去重后的 docId（跨租户）。
    /// 供 TreeGraph.Api 的 OrphanedFileCleanupService 做差集对比。
    /// </summary>
    /// <summary>
    /// 列出未删除文档的 docId，可按宿主类型过滤（孤儿清理只取 eav-binding，避免误删核查照片等）。
    /// </summary>
    [HttpGet("all-doc-ids")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllDocIds([FromQuery] string? hostType, CancellationToken ct)
        => Ok(await files.GetAllDocIdsAsync(hostType, ct));

    [DebuggerDisableUserUnhandledExceptions]                    // ★
    private async Task<IActionResult> FullDownloadAsync(Guid id, CancellationToken ct)
    {
        DownloadResult? full;
        try
        {
            full = await files.DownloadAsync(id, null, null, ct);
        }
        catch (RangeNotSatisfiableException)
        {
            return StatusCode(StatusCodes.Status500InternalServerError);
        }

        if (full is null) return NotFound();

        var contentType = string.IsNullOrWhiteSpace(full.Metadata.ContentType)
            ? "application/octet-stream"
            : full.Metadata.ContentType;

        return File(full.Content, contentType, full.Metadata.FileName);
    }
}