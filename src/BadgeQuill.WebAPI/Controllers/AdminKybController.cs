using BadgeQuill.Application.Features.AdminKyb.Commands;
using BadgeQuill.Application.Features.AdminKyb.Queries;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Application.Features.Organizations.Queries;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/admin/kyb")]
[Authorize(Roles = nameof(UserRole.PlatformAdmin))]
public sealed class AdminKybController(ISender sender) : ControllerBase
{
    [HttpGet("requests")]
    [ProducesResponseType<IReadOnlyList<KybRequestDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<KybRequestDto>>> GetQueueAsync(
        [FromQuery] KybStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetKybRequestsQueueQuery(status, page, pageSize), cancellationToken);
        return Ok(result);
    }

    [HttpGet("requests/{id:guid}/files/{fileType}")]
    public async Task<IActionResult> DownloadKybFileAsync(
        Guid id,
        string fileType,
        CancellationToken cancellationToken)
    {
        var file = await sender.Send(new DownloadKybFileQuery(id, fileType), cancellationToken);
        return File(file.ContentStream, file.ContentType, file.DownloadFileName);
    }

    [HttpPost("requests/{id:guid}/approve")]
    [ProducesResponseType<KybRequestDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KybRequestDto>> ApproveAsync(
        Guid id,
        [FromBody] ApproveKybRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ApproveKybRequestCommand(id, request?.ReviewNote, GetClientIp()),
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("requests/{id:guid}/reject")]
    [ProducesResponseType<KybRequestDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KybRequestDto>> RejectAsync(
        Guid id,
        [FromBody] RejectKybRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RejectKybRequestCommand(id, request.ReviewNote, GetClientIp()),
            cancellationToken);

        return Ok(result);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record ApproveKybRequest(string? ReviewNote);

public sealed record RejectKybRequest(string ReviewNote);
