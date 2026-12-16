using BadgeQuill.Application.Features.Auth.Commands;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Application.Features.Auth.Queries;
using BadgeQuill.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AuthTokensResponse>> RegisterAsync(
        [FromBody] RegisterOrganizationRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RegisterOrganizationCommand(
            request.OrganizationName,
            request.OrganizationSlug,
            request.WebsiteDomain,
            request.FullName,
            request.Email,
            request.Password,
            GetClientIp(),
            Request.Headers.UserAgent.ToString());

        var result = await sender.Send(command, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthTokensResponse>> LoginAsync(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var command = new LoginCommand(
            request.Email,
            request.Password,
            GetClientIp(),
            Request.Headers.UserAgent.ToString());

        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<AuthTokensResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthTokensResponse>> RefreshAsync(
        [FromBody] RefreshSessionRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RefreshSessionCommand(
            request.RefreshToken,
            GetClientIp(),
            Request.Headers.UserAgent.ToString());

        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAsync(
        [FromBody] LogoutRequest request,
        CancellationToken cancellationToken)
    {
        await sender.Send(new LogoutCommand(request.RefreshToken), cancellationToken);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CurrentUserDto>> GetMeAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCurrentUserQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("verify-corporate-email/send-otp")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<OtpDispatchResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OtpDispatchResponse>> SendCorporateEmailOtpAsync(
        [FromBody] SendCorporateEmailOtpRequest request,
        CancellationToken cancellationToken)
    {
        var command = new SendCorporateEmailOtpCommand(request.CorporateEmail, GetClientIp());
        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPost("verify-corporate-email/confirm")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<CorporateEmailConfirmedResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CorporateEmailConfirmedResponse>> ConfirmCorporateEmailOtpAsync(
        [FromBody] ConfirmCorporateEmailOtpRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ConfirmCorporateEmailOtpCommand(request.CorporateEmail, request.OtpCode, GetClientIp());
        var result = await sender.Send(command, cancellationToken);
        return Ok(result);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record RegisterOrganizationRequest(
    string OrganizationName,
    string? OrganizationSlug,
    string? WebsiteDomain,
    string FullName,
    string Email,
    string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshSessionRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record SendCorporateEmailOtpRequest(string CorporateEmail);

public sealed record ConfirmCorporateEmailOtpRequest(string CorporateEmail, string OtpCode);
