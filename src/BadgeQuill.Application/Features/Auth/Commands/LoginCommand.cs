using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Auth.Commands;

public sealed record LoginCommand(
    string Email,
    string Password,
    string? ClientIp = null,
    string? UserAgent = null) : IRequest<AuthTokensResponse>;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class LoginCommandHandler(
    IApplicationDbContext dbContext,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<JwtOptions> jwtOptions)
    : IRequestHandler<LoginCommand, AuthTokensResponse>
{
    public async Task<AuthTokensResponse> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.Email);

        // Selectively disable ONLY Tenant filter while keeping SoftDelete active
        var user = await dbContext.Users
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(u => u.Organization)
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedAppException("Invalid email or password.", "invalid_credentials");
        }

        if (user.OrganizationId.HasValue && user.Organization is null)
        {
            throw new UnauthorizedAppException("Organization is inactive or unavailable.", "organization_unavailable");
        }

        var passwordValid = passwordHasher.VerifyPassword(
            request.Password,
            user.PasswordHash,
            user.PasswordSalt,
            user.PasswordIterations);

        if (!passwordValid)
        {
            throw new UnauthorizedAppException("Invalid email or password.", "invalid_credentials");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        user.LastLoginAtUtc = now;

        var rawRefreshToken = CryptoTokenHelper.GenerateOpaqueToken();
        var refreshDays = jwtOptions.Value.RefreshTokenDays > 0 ? jwtOptions.Value.RefreshTokenDays : 7;
        var refreshExpiresAt = now.AddDays(refreshDays);

        var refreshToken = new RefreshToken
        {
            UserId = user.Id,
            TokenFamilyId = Guid.CreateVersion7(),
            TokenHash = CryptoTokenHelper.ComputeSha256Hex(rawRefreshToken),
            ExpiresAtUtc = refreshExpiresAt,
            CreatedByIpHmac = ipHashService.HashIpAddress(request.ClientIp),
            UserAgent = TrimUserAgent(request.UserAgent)
        };

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = jwtTokenService.CreateAccessToken(user);

        return new AuthTokensResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            rawRefreshToken,
            refreshExpiresAt,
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
