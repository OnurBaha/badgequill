using BadgeQuill.Application.Features.Templates;
using BadgeQuill.Application.Features.Templates.Dtos;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/templates")]
[Authorize]
public sealed class TemplatesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TemplateSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TemplateSummaryDto>>> GetAllAsync(
        [FromQuery] DocumentCategory? category,
        [FromQuery] bool? isActive,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetTemplatesQuery(category, isActive), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TemplateDetailDto>> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetTemplateByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType<IReadOnlyList<TemplateVersionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TemplateVersionDto>>> GetVersionsAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetTemplateVersionsQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TemplateDetailDto>> CreateAsync(
        [FromBody] CreateTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateTemplateCommand(
            request.Name,
            request.Category,
            request.Orientation,
            request.BaseStyle,
            request.DefaultValidityDays,
            request.PrimarySignerId,
            request.SecondarySignerId,
            request.LayoutConfigJson,
            request.SchemaFieldsJson);

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TemplateDetailDto>> UpdateAsync(
        Guid id,
        [FromBody] UpdateTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateTemplateCommand(
            id,
            request.Name,
            request.Category,
            request.Orientation,
            request.BaseStyle,
            request.DefaultValidityDays,
            request.IsActive,
            request.PrimarySignerId,
            request.SecondarySignerId,
            request.LayoutConfigJson,
            request.SchemaFieldsJson);

        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteTemplateCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/background")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType<TemplateDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TemplateDetailDto>> UploadBackgroundAsync(
        Guid id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ValidationAppException("File", "Background image file is required.");
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(new UploadTemplateBackgroundCommand(id, stream, file.FileName), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/preview-pdf")]
    public async Task<IActionResult> PreviewPdfAsync(
        Guid id,
        [FromBody] PreviewTemplateRequest? request,
        CancellationToken cancellationToken)
    {
        var bytes = await sender.Send(
            new PreviewTemplatePdfCommand(id, request?.SampleRecipientName, request?.SampleTitle, request?.SampleMetadataJson),
            cancellationToken);

        return File(bytes, "application/pdf", $"template-{id:N}-preview.pdf");
    }
}

public sealed record CreateTemplateRequest(
    string Name,
    DocumentCategory Category,
    TemplateOrientation Orientation,
    TemplateBaseStyle BaseStyle,
    int? DefaultValidityDays,
    Guid? PrimarySignerId,
    Guid? SecondarySignerId,
    string? LayoutConfigJson,
    string? SchemaFieldsJson);

public sealed record UpdateTemplateRequest(
    string Name,
    DocumentCategory Category,
    TemplateOrientation Orientation,
    TemplateBaseStyle BaseStyle,
    int? DefaultValidityDays,
    bool IsActive,
    Guid? PrimarySignerId,
    Guid? SecondarySignerId,
    string? LayoutConfigJson,
    string? SchemaFieldsJson);

public sealed record PreviewTemplateRequest(
    string? SampleRecipientName,
    string? SampleTitle,
    string? SampleMetadataJson);
