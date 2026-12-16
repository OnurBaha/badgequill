using BadgeQuill.Application.Features.Organizations.Commands;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Application.Features.Organizations.Queries;
using BadgeQuill.Core.Exceptions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/organization")]
[Authorize]
public sealed class OrganizationController(ISender sender) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<OrganizationProfileDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OrganizationProfileDto>> GetProfileAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetOrganizationProfileQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPut("profile")]
    [ProducesResponseType<OrganizationProfileDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OrganizationProfileDto>> UpdateProfileAsync(
        [FromBody] UpdateOrganizationProfileRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateOrganizationProfileCommand(
            request.Name,
            request.LegalEntityName,
            request.WebsiteDomain,
            request.PrimaryColor,
            request.RequireApprovalWorkflow,
            request.EnablePublicDirectory,
            request.RenewalReminderDays,
            GetClientIp());

        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPost("dns-verification/generate")]
    [ProducesResponseType<DnsTokenResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DnsTokenResponse>> GenerateDnsTokenAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GenerateDnsVerificationTokenCommand(GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("dns-verification/check")]
    [ProducesResponseType<DnsVerificationResultDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DnsVerificationResultDto>> CheckDnsAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CheckDnsVerificationCommand(GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("signing-keys/rotate")]
    [ProducesResponseType<SigningKeyInfoDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SigningKeyInfoDto>> RotateSigningKeyAsync(CancellationToken cancellationToken)
    {
        var baseApiUrl = $"{Request.Scheme}://{Request.Host}";
        var result = await sender.Send(new RotateOrganizationSigningKeyCommand(baseApiUrl, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("kyb-request")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(22 * 1024 * 1024)]
    [ProducesResponseType<KybRequestDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<KybRequestDto>> SubmitKybAsync(
        [FromForm] SubmitKybFormRequest form,
        CancellationToken cancellationToken)
    {
        if (form.TaxCertificateFile is null || form.TaxCertificateFile.Length == 0)
        {
            throw new ValidationAppException(nameof(form.TaxCertificateFile), "Tax certificate file is required.");
        }

        await using var taxStream = form.TaxCertificateFile.OpenReadStream();
        await using var authStream = form.AuthorizationLetterFile?.OpenReadStream();

        var command = new SubmitKybRequestCommand(
            form.LegalEntityName,
            form.TaxNumber,
            form.TaxOffice,
            form.MersisNumber,
            taxStream,
            form.TaxCertificateFile.FileName,
            authStream,
            form.AuthorizationLetterFile?.FileName,
            GetClientIp());

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("kyb-request/latest")]
    [ProducesResponseType<KybRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<KybRequestDto>> GetLatestKybAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetLatestKybRequestQuery(), cancellationToken);
        return result is null ? NoContent() : Ok(result);
    }

    [HttpGet("kyb-request/{id:guid}/files/{fileType}")]
    public async Task<IActionResult> DownloadOwnKybFileAsync(
        Guid id,
        string fileType,
        CancellationToken cancellationToken)
    {
        var file = await sender.Send(new DownloadKybFileQuery(id, fileType), cancellationToken);
        return File(file.ContentStream, file.ContentType, file.DownloadFileName);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record UpdateOrganizationProfileRequest(
    string Name,
    string? LegalEntityName,
    string? WebsiteDomain,
    string PrimaryColor,
    bool RequireApprovalWorkflow,
    bool EnablePublicDirectory,
    int[]? RenewalReminderDays);

public sealed class SubmitKybFormRequest
{
    public string LegalEntityName { get; set; } = string.Empty;
    public string TaxNumber { get; set; } = string.Empty;
    public string TaxOffice { get; set; } = string.Empty;
    public string? MersisNumber { get; set; }
    public IFormFile? TaxCertificateFile { get; set; }
    public IFormFile? AuthorizationLetterFile { get; set; }
}
