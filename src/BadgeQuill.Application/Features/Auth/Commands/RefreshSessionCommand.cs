using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Auth.Commands;

public sealed record RefreshSessionCommand(
    string RefreshToken,
    string? ClientIp = null,
    string? UserAgent = null) : IRequest<AuthTokensResponse>;

public sealed class RefreshSessionCommandValidator : AbstractValidator<RefreshSessionCommand>
{
    public RefreshSessionCommandValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
    }
}

public sealed class RefreshSessionCommandHandler(
    IApplicationDbContext dbContext,
    IJwtTokenService jwtTokenService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<JwtOptions> jwtOptions)
    : IRequestHandler<RefreshSessionCommand, AuthTokensResponse>
{
    public async Task<AuthTokensResponse> Handle(RefreshSessionCommand request, CancellationToken cancellationToken)
    {
        var tokenHash = CryptoTokenHelper.ComputeSha256Hex(request.RefreshToken.Trim());
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        var existingToken = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (existingToken is null)
        {
            throw new UnauthorizedAppException("Refresh token is invalid.", "invalid_refresh_token");
        }

        // Reuse Detection: a previously rotated or revoked token was replayed!
        // Immediately revoke the entire token family to contain credential theft.
        if (existingToken.IsRevoked)
        {
            var activeFamilyTokens = await dbContext.RefreshTokens
                .Where(t => t.TokenFamilyId == existingToken.TokenFamilyId && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var familyToken in activeFamilyTokens)
            {
                familyToken.RevokedAtUtc = now;
                familyToken.RevocationReason = "Refresh token reuse detected";
            }

            var owner = await dbContext.Users
                .IgnoreQueryFilters([QueryFilterNames.Tenant])
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == existingToken.UserId, cancellationToken);

            dbContext.AuditLogs.Add(new AuditLog
            {
                OrganizationId = owner?.OrganizationId,
                UserId = existingToken.UserId,
                Action = "RefreshTokenReuseDetected",
                EntityType = nameof(RefreshToken),
                EntityId = existingToken.TokenFamilyId.ToString(),
                DetailsJson = $$"""{"revokedFamilyTokens":{{activeFamilyTokens.Count}}}""",
                IpHmac = ipHashService.HashIpAddress(request.ClientIp)
            });

            await dbContext.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAppException(
                "Session has been revoked due to suspicious token reuse.",
                "token_reuse_detected");
        }

        if (existingToken.IsExpired(now))
        {
            existingToken.RevokedAtUtc = now;
            existingToken.RevocationReason = "Expired";
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAppException("Refresh token has expired.", "refresh_token_expired");
        }

        var user = await dbContext.Users
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(u => u.Organization)
            .FirstOrDefaultAsync(u => u.Id == existingToken.UserId, cancellationToken);

        if (user is null || !user.IsActive || (user.OrganizationId.HasValue && user.Organization is null))
        {
            existingToken.RevokedAtUtc = now;
            existingToken.RevocationReason = "User inactive";
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAppException("Account is no longer active.", "account_inactive");
        }

        // Rotate: revoke current token and issue a fresh child in the same TokenFamilyId
        var newRawRefreshToken = CryptoTokenHelper.GenerateOpaqueToken();
        var newTokenHash = CryptoTokenHelper.ComputeSha256Hex(newRawRefreshToken);
        var refreshDays = jwtOptions.Value.RefreshTokenDays > 0 ? jwtOptions.Value.RefreshTokenDays : 7;
        var newExpiresAt = now.AddDays(refreshDays);

        existingToken.RevokedAtUtc = now;
        existingToken.RevocationReason = "Rotated";
        existingToken.ReplacedByTokenHash = newTokenHash;

        var replacementToken = new RefreshToken
        {
            UserId = user.Id,
            TokenFamilyId = existingToken.TokenFamilyId,
            TokenHash = newTokenHash,
            ExpiresAtUtc = newExpiresAt,
            CreatedByIpHmac = ipHashService.HashIpAddress(request.ClientIp),
            UserAgent = TrimUserAgent(request.UserAgent)
        };

        dbContext.RefreshTokens.Add(replacementToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = jwtTokenService.CreateAccessToken(user);

        return new AuthTokensResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            newRawRefreshToken,
            newExpiresAt,
            AuthMappings.ToCurrentUserDto(user, user.Organization));
    }

    private static string? TrimUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        var trimmed = userAgent.Trim();
        return trimmed.Length > 512 ? trimmed[..512] : trimmed;
    }
}
