using System.Text.RegularExpressions;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Auth.Commands;

public sealed record RegisterOrganizationCommand(
    string OrganizationName,
    string? OrganizationSlug,
    string? WebsiteDomain,
    string FullName,
    string Email,
    string Password,
    string? ClientIp = null,
    string? UserAgent = null) : IRequest<AuthTokensResponse>;

public sealed partial class RegisterOrganizationCommandValidator : AbstractValidator<RegisterOrganizationCommand>
{
    public RegisterOrganizationCommandValidator()
    {
        RuleFor(x => x.OrganizationName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(200);

        RuleFor(x => x.OrganizationSlug)
            .MaximumLength(100)
            .Matches(SlugRegex())
            .When(x => !string.IsNullOrWhiteSpace(x.OrganizationSlug))
            .WithMessage("Organization slug must contain only lowercase letters, numbers, and hyphens.");

        RuleFor(x => x.WebsiteDomain)
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.WebsiteDomain));

        RuleFor(x => x.FullName)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(200);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(320);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character.");
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled)]
    private static partial Regex SlugRegex();
}

public sealed partial class RegisterOrganizationCommandHandler(
    IApplicationDbContext dbContext,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<JwtOptions> jwtOptions)
    : IRequestHandler<RegisterOrganizationCommand, AuthTokensResponse>
{
    public async Task<AuthTokensResponse> Handle(RegisterOrganizationCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.Email);
        var slug = string.IsNullOrWhiteSpace(request.OrganizationSlug)
            ? BuildSlug(request.OrganizationName)
            : TextNormalizer.NormalizeSlug(request.OrganizationSlug);

        if (string.IsNullOrWhiteSpace(slug))
        {
            throw new ValidationAppException(nameof(request.OrganizationSlug), "A valid organization slug could not be derived.");
        }

        var emailExists = await dbContext.Users
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (emailExists)
        {
            throw new ConflictAppException("An account with this email already exists.", "email_already_exists");
        }

        var slugExists = await dbContext.Organizations
            .AsNoTracking()
            .AnyAsync(o => o.Slug == slug, cancellationToken);

        if (slugExists)
        {
            throw new ConflictAppException("This organization slug is already taken.", "slug_already_exists");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var passwordHash = passwordHasher.HashPassword(request.Password);

        var organization = new Organization
        {
            Name = request.OrganizationName,
            Slug = slug,
            WebsiteDomain = string.IsNullOrWhiteSpace(request.WebsiteDomain)
                ? null
                : TextNormalizer.NormalizeDomain(request.WebsiteDomain),
            TrustTier = TrustTier.Unverified
        };

        var user = new User
        {
            OrganizationId = organization.Id,
            FullName = request.FullName,
            Email = request.Email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = passwordHash.Hash,
            PasswordSalt = passwordHash.Salt,
            PasswordIterations = passwordHash.Iterations,
            Role = UserRole.OrgAdmin,
            IsActive = true,
            LastLoginAtUtc = now
        };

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

        var auditLog = new AuditLog
        {
            OrganizationId = organization.Id,
            UserId = user.Id,
            Action = "OrganizationRegistered",
            EntityType = nameof(Organization),
            EntityId = organization.Id.ToString(),
            DetailsJson = $$"""{"slug":"{{slug}}"}""",
            IpHmac = refreshToken.CreatedByIpHmac
        };

        dbContext.Organizations.Add(organization);
        dbContext.Users.Add(user);
        dbContext.RefreshTokens.Add(refreshToken);
        dbContext.AuditLogs.Add(auditLog);

        await dbContext.SaveChangesAsync(cancellationToken);

        var accessToken = jwtTokenService.CreateAccessToken(user);

        return new AuthTokensResponse(
            accessToken.Token,
            accessToken.ExpiresAtUtc,
            rawRefreshToken,
            refreshExpiresAt,
            AuthMappings.ToCurrentUserDto(user, organization));
    }

    private static string BuildSlug(string name)
    {
        var lower = TextNormalizer.NormalizeUnicode(name)
            .Replace('ı', 'i')
            .Replace('İ', 'i')
            .Replace('ğ', 'g')
            .Replace('Ğ', 'g')
            .Replace('ü', 'u')
            .Replace('Ü', 'u')
            .Replace('ş', 's')
            .Replace('Ş', 's')
            .Replace('ö', 'o')
            .Replace('Ö', 'o')
            .Replace('ç', 'c')
            .Replace('Ç', 'c')
            .ToLowerInvariant();

        var sanitized = NonAlphanumericRegex().Replace(lower, "-").Trim('-');
        return sanitized.Length > 100 ? sanitized[..100].TrimEnd('-') : sanitized;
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

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.Compiled)]
    private static partial Regex NonAlphanumericRegex();
}
