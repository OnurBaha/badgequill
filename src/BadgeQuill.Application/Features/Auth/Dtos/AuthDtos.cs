namespace BadgeQuill.Application.Features.Auth.Dtos;

public sealed record AuthTokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    CurrentUserDto User);

public sealed record CurrentUserDto(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    Guid? OrganizationId,
    OrganizationSummaryDto? Organization);

public sealed record OrganizationSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    string? WebsiteDomain,
    string TrustTier,
    bool DnsVerified,
    bool DomainEmailVerified,
    bool RequireApprovalWorkflow);

public sealed record OtpDispatchResponse(
    string MaskedEmail,
    DateTime ExpiresAtUtc,
    int MaxAttempts);

public sealed record CorporateEmailConfirmedResponse(
    string VerifiedEmail,
    DateTime VerifiedAtUtc,
    string TrustTier);
