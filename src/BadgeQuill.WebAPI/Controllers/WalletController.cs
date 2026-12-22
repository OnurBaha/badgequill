using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Application.Features.Wallet;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
public sealed class WalletController(ISender sender) : ControllerBase
{
    [HttpPost("api/public/wallet/request-otp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<OtpDispatchResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OtpDispatchResponse>> RequestOtpAsync(
        [FromBody] WalletEmailRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RequestWalletOtpCommand(request.Email, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("api/public/wallet/verify-otp")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<WalletAuthResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletAuthResponse>> VerifyOtpAsync(
        [FromBody] WalletVerifyOtpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new VerifyWalletOtpCommand(request.Email, request.OtpCode, GetClientIp()),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("api/public/u/{slug}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicVerify)]
    [ProducesResponseType<PublicWalletPortfolioResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicWalletPortfolioResponse>> GetPublicPortfolioAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetPublicWalletPortfolioQuery(slug), cancellationToken);
        return Ok(result);
    }

    [HttpGet("api/wallet/me")]
    [Authorize(Policy = WalletAuthDefaults.PolicyName)]
    [ProducesResponseType<WalletOverviewResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletOverviewResponse>> GetMyWalletAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetMyWalletQuery(GetWalletEmail()), cancellationToken);
        return Ok(result);
    }

    [HttpPut("api/wallet/profile")]
    [Authorize(Policy = WalletAuthDefaults.PolicyName)]
    [ProducesResponseType<WalletProfileDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletProfileDto>> UpdateProfileAsync(
        [FromBody] UpdateWalletProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpdateWalletProfileCommand(
                GetWalletEmail(),
                request.DisplayName,
                request.Headline,
                request.PublicSlug,
                request.IsPublicProfileEnabled),
            cancellationToken);
        return Ok(result);
    }

    [HttpPut("api/wallet/documents/{documentId:guid}/visibility")]
    [Authorize(Policy = WalletAuthDefaults.PolicyName)]
    [ProducesResponseType<WalletCredentialItemDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletCredentialItemDto>> ToggleDocumentVisibilityAsync(
        Guid documentId,
        [FromBody] ToggleWalletVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ToggleWalletDocumentVisibilityCommand(GetWalletEmail(), documentId, request.IsPublicInWallet),
            cancellationToken);
        return Ok(result);
    }

    private string GetWalletEmail() =>
        User.FindFirst(CustomClaimTypes.WalletEmail)?.Value
        ?? throw new UnauthorizedAppException("Wallet session email claim is missing.");

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record WalletEmailRequest(string Email);
public sealed record WalletVerifyOtpRequest(string Email, string OtpCode);
public sealed record UpdateWalletProfileRequest(
    string DisplayName,
    string? Headline,
    string PublicSlug,
    bool IsPublicProfileEnabled);
public sealed record ToggleWalletVisibilityRequest(bool IsPublicInWallet);
