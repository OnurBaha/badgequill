using BadgeQuill.Application.Features.ExternalApi;
using BadgeQuill.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/v1/external/documents")]
[EnableRateLimiting(RateLimitPolicies.PublicVerify)]
public sealed class ExternalDocumentsController(ISender sender) : ControllerBase
{
    [HttpPost]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.Scheme, Policy = ApiKeyAuthenticationDefaults.PolicyDocumentsWrite)]
    [ProducesResponseType<ExternalDocumentResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ExternalDocumentResponse>> IssueDocumentAsync(
        [FromBody] ExternalIssueDocumentRequest request,
        CancellationToken cancellationToken)
    {
        var baseApiUrl = $"{Request.Scheme}://{Request.Host}";
        var command = new ExternalIssueDocumentCommand(
            request.TemplateId,
            request.Title,
            request.RecipientName,
            request.RecipientEmail,
            request.ExpiresAtUtc,
            request.MetadataJson,
            baseApiUrl,
            HttpContext.Connection.RemoteIpAddress?.ToString());

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("{code}")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.Scheme, Policy = ApiKeyAuthenticationDefaults.PolicyDocumentsRead)]
    [ProducesResponseType<ExternalDocumentResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ExternalDocumentResponse>> GetByCodeAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var baseApiUrl = $"{Request.Scheme}://{Request.Host}";
        var result = await sender.Send(new ExternalGetDocumentByCodeQuery(code, baseApiUrl), cancellationToken);
        return Ok(result);
    }
}

public sealed record ExternalIssueDocumentRequest(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime? ExpiresAtUtc,
    string? MetadataJson);
