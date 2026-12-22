using BadgeQuill.Application.Features.Documents.Batches;
using BadgeQuill.Application.Features.Documents.Commands;
using BadgeQuill.Application.Features.Documents.Dtos;
using BadgeQuill.Application.Features.Documents.Historical;
using BadgeQuill.Application.Features.Documents.Queries;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Models;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/documents")]
[Authorize]
public sealed class DocumentsController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<DocumentListItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<DocumentListItemDto>>> GetAllAsync(
        [FromQuery] DocumentStatus? status,
        [FromQuery] DocumentCategory? category,
        [FromQuery] string? search,
        [FromQuery] int? expiringWithinDays,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(
            new GetDocumentsQuery(status, category, search, expiringWithinDays, page, pageSize),
            cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DocumentDetailDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetDocumentByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DocumentDetailDto>> CreateAsync(
        [FromBody] CreateDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateDocumentCommand(
            request.TemplateId,
            request.Title,
            request.RecipientName,
            request.RecipientEmail,
            request.ExpiresAtUtc,
            request.MetadataJson,
            request.SaveAsDraft,
            GetClientIp());

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DocumentDetailDto>> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ApproveDocumentCommand(id, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DocumentDetailDto>> RejectAsync(
        Guid id,
        [FromBody] DocumentReasonRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RejectDocumentCommand(id, request.Reason, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/revoke")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DocumentDetailDto>> RevokeAsync(
        Guid id,
        [FromBody] DocumentReasonRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RevokeDocumentCommand(id, request.Reason, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/renew")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DocumentDetailDto>> RenewAsync(
        Guid id,
        [FromBody] RenewDocumentRequest? request,
        CancellationToken cancellationToken)
    {
        var command = new RenewDocumentCommand(
            id,
            request?.NewExpiresAtUtc,
            request?.UpdatedTitle,
            request?.UpdatedMetadataJson,
            GetClientIp());

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("{id:guid}/pdf")]
    public async Task<IActionResult> DownloadPdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await sender.Send(new RenderDocumentBinaryQuery(id, AsPng: false), cancellationToken);
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpGet("{id:guid}/png")]
    public async Task<IActionResult> DownloadPngAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await sender.Send(new RenderDocumentBinaryQuery(id, AsPng: true), cancellationToken);
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpPost("batch-csv")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [ProducesResponseType<BatchSummaryDto>(StatusCodes.Status202Accepted)]
    public async Task<ActionResult<BatchSummaryDto>> EnqueueCsvBatchAsync(
        [FromForm] CsvBatchUploadForm form,
        CancellationToken cancellationToken)
    {
        if (form.CsvFile is null || form.CsvFile.Length == 0)
        {
            throw new ValidationAppException("CsvFile", "CSV file is required.");
        }

        await using var stream = form.CsvFile.OpenReadStream();
        var result = await sender.Send(
            new EnqueueCsvBatchCommand(form.TemplateId, form.BatchName, stream, form.CsvFile.FileName, GetClientIp()),
            cancellationToken);

        return Accepted(result);
    }

    [HttpGet("batches")]
    [ProducesResponseType<IReadOnlyList<BatchSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BatchSummaryDto>>> GetBatchesAsync(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetBatchesQuery(page, pageSize), cancellationToken);
        return Ok(result);
    }

    [HttpGet("batches/{batchId:guid}")]
    [ProducesResponseType<BatchSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchSummaryDto>> GetBatchByIdAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetBatchByIdQuery(batchId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("batches/{batchId:guid}/zip")]
    public async Task<IActionResult> DownloadBatchZipAsync(Guid batchId, CancellationToken cancellationToken)
    {
        var file = await sender.Send(new DownloadBatchZipQuery(batchId), cancellationToken);
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpPost("import-historical")]
    [ProducesResponseType<DocumentDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<DocumentDetailDto>> ImportHistoricalAsync(
        [FromBody] ImportHistoricalDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ImportHistoricalDocumentCommand(
                request.TemplateId,
                request.Title,
                request.RecipientName,
                request.RecipientEmail,
                request.HistoricalIssuedAtUtc,
                request.ExpiresAtUtc,
                request.LegacyCode,
                request.MetadataJson,
                GetClientIp()),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("import-historical-csv")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType<HistoricalImportCsvResultDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<HistoricalImportCsvResultDto>> ImportHistoricalCsvAsync(
        [FromForm] HistoricalCsvUploadForm form,
        CancellationToken cancellationToken)
    {
        if (form.CsvFile is null || form.CsvFile.Length == 0)
        {
            throw new ValidationAppException("CsvFile", "CSV file is required.");
        }

        await using var stream = form.CsvFile.OpenReadStream();
        var result = await sender.Send(
            new ImportHistoricalCsvCommand(form.TemplateId, stream, form.CsvFile.FileName, GetClientIp()),
            cancellationToken);

        return Ok(result);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record ImportHistoricalDocumentRequest(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime HistoricalIssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string? LegacyCode,
    string? MetadataJson);

public sealed class HistoricalCsvUploadForm
{
    public Guid TemplateId { get; set; }
    public IFormFile? CsvFile { get; set; }
}

public sealed record CreateDocumentRequest(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime? ExpiresAtUtc,
    string? MetadataJson,
    bool SaveAsDraft = false);

public sealed record DocumentReasonRequest(string Reason);

public sealed record RenewDocumentRequest(
    DateTime? NewExpiresAtUtc,
    string? UpdatedTitle,
    string? UpdatedMetadataJson);

public sealed class CsvBatchUploadForm
{
    public Guid TemplateId { get; set; }
    public string BatchName { get; set; } = string.Empty;
    public IFormFile? CsvFile { get; set; }
}
