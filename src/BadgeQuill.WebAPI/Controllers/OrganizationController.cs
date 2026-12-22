using BadgeQuill.Application.Features.FraudReports;
using BadgeQuill.Application.Features.Organizations.Commands;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Application.Features.Organizations.Queries;
using BadgeQuill.Application.Features.Organizations.Signers;
using BadgeQuill.Application.Features.Organizations.Team;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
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

    [HttpPost("logo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadLogoAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ValidationAppException("File", "Logo image file is required.");
        }

        await using var stream = file.OpenReadStream();
        var logoPath = await sender.Send(new UploadOrganizationLogoCommand(stream, file.FileName, GetClientIp()), cancellationToken);
        return Ok(new { logoPath });
    }

    [HttpGet("signers")]
    [ProducesResponseType<IReadOnlyList<SignerDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SignerDto>>> GetSignersAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSignersQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("signers")]
    [ProducesResponseType<SignerDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SignerDto>> CreateSignerAsync(
        [FromBody] SignerMutationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreateSignerCommand(request.FullName, request.Title, request.IsDefault), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut("signers/{id:guid}")]
    [ProducesResponseType<SignerDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SignerDto>> UpdateSignerAsync(
        Guid id,
        [FromBody] SignerMutationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new UpdateSignerCommand(id, request.FullName, request.Title, request.IsDefault), cancellationToken);
        return Ok(result);
    }

    [HttpPost("signers/{id:guid}/signature")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType<SignerDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SignerDto>> UploadSignerSignatureAsync(
        Guid id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new ValidationAppException("File", "Signature image file is required.");
        }

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(new UploadSignerSignatureCommand(id, stream, file.FileName), cancellationToken);
        return Ok(result);
    }

    [HttpDelete("signers/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteSignerAsync(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteSignerCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpGet("team")]
    [ProducesResponseType<IReadOnlyList<TeamMemberDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TeamMemberDto>>> GetTeamAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetTeamMembersQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("team")]
    [ProducesResponseType<TeamMemberDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TeamMemberDto>> CreateTeamMemberAsync(
        [FromBody] CreateTeamMemberRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateTeamMemberCommand(request.FullName, request.Email, request.TemporaryPassword, request.Role),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut("team/{userId:guid}")]
    [ProducesResponseType<TeamMemberDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TeamMemberDto>> UpdateTeamMemberAsync(
        Guid userId,
        [FromBody] UpdateTeamMemberRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new UpdateTeamMemberCommand(userId, request.Role, request.IsActive), cancellationToken);
        return Ok(result);
    }

    [HttpDelete("team/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteTeamMemberAsync(Guid userId, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteTeamMemberCommand(userId), cancellationToken);
        return NoContent();
    }

    [HttpGet("fraud-reports")]
    [ProducesResponseType<IReadOnlyList<FraudReportDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<FraudReportDto>>> GetFraudReportsAsync(
        [FromQuery] FraudReportStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetFraudReportsQuery(status, page, pageSize), cancellationToken);
        return Ok(result);
    }

    [HttpPost("fraud-reports/{id:guid}/resolve")]
    [ProducesResponseType<FraudReportDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<FraudReportDto>> ResolveFraudReportAsync(
        Guid id,
        [FromBody] ResolveFraudReportRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ResolveFraudReportCommand(id, request.NewStatus, request.ResolutionNote, GetClientIp()),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("security-alerts")]
    [ProducesResponseType<SecurityAlertsOverviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SecurityAlertsOverviewDto>> GetSecurityAlertsAsync(
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSecurityAlertsQuery(), cancellationToken);
        return Ok(result);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record ResolveFraudReportRequest(FraudReportStatus NewStatus, string? ResolutionNote);

public sealed record SignerMutationRequest(string FullName, string Title, bool IsDefault);

public sealed record CreateTeamMemberRequest(string FullName, string Email, string TemporaryPassword, UserRole Role);

public sealed record UpdateTeamMemberRequest(UserRole Role, bool IsActive);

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
