using System.Security.Cryptography;
using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Auth;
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

namespace BadgeQuill.Application.Features.Wallet;

public sealed record WalletProfileDto(
    Guid Id,
    string Email,
    string PublicSlug,
    string DisplayName,
    string? Headline,
    bool IsPublicProfileEnabled,
    DateTime CreatedAtUtc);

public sealed record WalletCredentialItemDto(
    Guid DocumentId,
    string DocumentCode,
    string Title,
    string Category,
    string RecipientName,
    string OrganizationName,
    string OrganizationSlug,
    string OrganizationTrustTier,
    string? VerifiedDomain,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    bool IsExpired,
    bool IsPublicInWallet,
    string VerifyUrl);

public sealed record WalletOverviewResponse(
    WalletProfileDto Profile,
    IReadOnlyList<WalletCredentialItemDto> Credentials);

public sealed record WalletAuthResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    WalletProfileDto Profile);

public sealed record PublicWalletPortfolioResponse(
    string PublicSlug,
    string DisplayName,
    string? Headline,
    int CredentialCount,
    IReadOnlyList<WalletCredentialItemDto> Credentials);

// 1. Request passwordless Wallet OTP
public sealed record RequestWalletOtpCommand(string Email, string? ClientIp = null)
    : IRequest<OtpDispatchResponse>;

public sealed class RequestWalletOtpCommandValidator : AbstractValidator<RequestWalletOtpCommand>
{
    public RequestWalletOtpCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
    }
}

public sealed class RequestWalletOtpCommandHandler(
    IApplicationDbContext dbContext,
    IIpHashService ipHashService,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    IOptions<SecurityOptions> securityOptions)
    : IRequestHandler<RequestWalletOtpCommand, OtpDispatchResponse>
{
    public async Task<OtpDispatchResponse> Handle(RequestWalletOtpCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.Email);
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        var activeOtps = await dbContext.RecipientWalletOtps
            .Where(o => o.NormalizedEmail == normalizedEmail && o.ConsumedAtUtc == null && o.InvalidatedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var stale in activeOtps)
        {
            stale.InvalidatedAtUtc = now;
        }

        var lifetimeMinutes = securityOptions.Value.OtpLifetimeMinutes > 0 ? securityOptions.Value.OtpLifetimeMinutes : 10;
        var maxAttempts = securityOptions.Value.OtpMaxAttempts > 0 ? securityOptions.Value.OtpMaxAttempts : 5;
        var expiresAtUtc = now.AddMinutes(lifetimeMinutes);
        var plainOtp = CryptoTokenHelper.GenerateNumericOtp(6);

        var otpEntity = new RecipientWalletOtp
        {
            Id = Guid.CreateVersion7(),
            Email = request.Email.Trim(),
            NormalizedEmail = normalizedEmail,
            ExpiresAtUtc = expiresAtUtc,
            AttemptCount = 0,
            RequestedByIpHmac = ipHashService.HashIpAddress(request.ClientIp)
        };

        otpEntity.OtpHash = ipHashService.ComputeKeyedHash($"{otpEntity.Id:N}:{plainOtp}", "recipient-wallet-otp");

        dbContext.RecipientWalletOtps.Add(otpEntity);
        await dbContext.SaveChangesAsync(cancellationToken);

        await emailService.SendWalletOtpEmailAsync(normalizedEmail, plainOtp, lifetimeMinutes, cancellationToken);

        return new OtpDispatchResponse(AuthMappings.MaskEmail(normalizedEmail), expiresAtUtc, maxAttempts);
    }
}

// 2. Verify OTP and issue Wallet JWT
public sealed record VerifyWalletOtpCommand(string Email, string OtpCode, string? ClientIp = null)
    : IRequest<WalletAuthResponse>;

public sealed class VerifyWalletOtpCommandValidator : AbstractValidator<VerifyWalletOtpCommand>
{
    public VerifyWalletOtpCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.OtpCode).NotEmpty().Matches(@"^\d{6}$").WithMessage("OTP code must be 6 digits.");
    }
}

public sealed class VerifyWalletOtpCommandHandler(
    IApplicationDbContext dbContext,
    IIpHashService ipHashService,
    IJwtTokenService jwtTokenService,
    IDateTimeProvider dateTimeProvider,
    IOptions<SecurityOptions> securityOptions)
    : IRequestHandler<VerifyWalletOtpCommand, WalletAuthResponse>
{
    public async Task<WalletAuthResponse> Handle(VerifyWalletOtpCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.Email);
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var maxAttempts = securityOptions.Value.OtpMaxAttempts > 0 ? securityOptions.Value.OtpMaxAttempts : 5;

        var otpEntity = await dbContext.RecipientWalletOtps
            .Where(o => o.NormalizedEmail == normalizedEmail && o.ConsumedAtUtc == null && o.InvalidatedAtUtc == null)
            .OrderByDescending(o => o.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (otpEntity is null || !otpEntity.IsUsable(now, maxAttempts))
        {
            throw new BusinessRuleAppException(
                "Verification code is missing, expired, or locked due to too many attempts.",
                "wallet_otp_invalid");
        }

        var expectedHash = ipHashService.ComputeKeyedHash($"{otpEntity.Id:N}:{request.OtpCode.Trim()}", "recipient-wallet-otp");
        var hashMatches = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(otpEntity.OtpHash),
            Encoding.UTF8.GetBytes(expectedHash));

        if (!hashMatches)
        {
            otpEntity.AttemptCount++;
            if (otpEntity.AttemptCount >= maxAttempts)
            {
                otpEntity.InvalidatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleAppException("Invalid verification code.", "wallet_otp_mismatch");
        }

        otpEntity.ConsumedAtUtc = now;

        var profile = await dbContext.RecipientWalletProfiles
            .FirstOrDefaultAsync(p => p.NormalizedEmail == normalizedEmail, cancellationToken);

        if (profile is null)
        {
            var sampleRecipientName = await dbContext.IssuedDocuments
                .IgnoreQueryFilters([QueryFilterNames.Tenant])
                .AsNoTracking()
                .Where(d => d.NormalizedRecipientEmail == normalizedEmail && d.Status == DocumentStatus.Issued)
                .OrderByDescending(d => d.IssuedAtUtc)
                .Select(d => d.RecipientName)
                .FirstOrDefaultAsync(cancellationToken);

            var displayName = !string.IsNullOrWhiteSpace(sampleRecipientName)
                ? sampleRecipientName
                : normalizedEmail.Split('@')[0];

            var baseSlug = TextNormalizer.NormalizeSlug(displayName);
            if (string.IsNullOrWhiteSpace(baseSlug) || baseSlug.Length < 3)
            {
                baseSlug = "recipient";
            }

            var candidateSlug = baseSlug;
            var suffixCounter = 0;
            while (await dbContext.RecipientWalletProfiles.AnyAsync(p => p.PublicSlug == candidateSlug, cancellationToken))
            {
                suffixCounter++;
                candidateSlug = $"{baseSlug}-{RandomNumberGenerator.GetInt32(1000, 9999)}";
                if (suffixCounter > 10)
                {
                    candidateSlug = $"{baseSlug}-{Guid.CreateVersion7():N}"[..Math.Min(baseSlug.Length + 9, 80)];
                    break;
                }
            }

            profile = new RecipientWalletProfile
            {
                Email = request.Email.Trim(),
                NormalizedEmail = normalizedEmail,
                DisplayName = displayName,
                PublicSlug = candidateSlug,
                IsPublicProfileEnabled = false
            };

            dbContext.RecipientWalletProfiles.Add(profile);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var token = jwtTokenService.CreateWalletAccessToken(profile);
        return new WalletAuthResponse(token.Token, token.ExpiresAtUtc, MapProfile(profile));
    }

    internal static WalletProfileDto MapProfile(RecipientWalletProfile p) => new(
        p.Id,
        p.Email,
        p.PublicSlug,
        p.DisplayName,
        p.Headline,
        p.IsPublicProfileEnabled,
        p.CreatedAtUtc);
}

// 3. Get Authenticated Recipient Wallet Overview
public sealed record GetMyWalletQuery(string WalletEmail) : IRequest<WalletOverviewResponse>;

public sealed class GetMyWalletQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetMyWalletQuery, WalletOverviewResponse>
{
    public async Task<WalletOverviewResponse> Handle(GetMyWalletQuery request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.WalletEmail);
        var profile = await dbContext.RecipientWalletProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.NormalizedEmail == normalizedEmail, cancellationToken)
            ?? throw new NotFoundAppException("Recipient wallet profile not found.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var verifyBase = brandOptions.Value.VerifyBaseUrl.TrimEnd('/');

        var docs = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .Where(d => d.NormalizedRecipientEmail == normalizedEmail && d.Status == DocumentStatus.Issued)
            .OrderByDescending(d => d.IssuedAtUtc ?? d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var items = docs.Select(d => MapCredential(d, now, verifyBase)).ToList();
        return new WalletOverviewResponse(VerifyWalletOtpCommandHandler.MapProfile(profile), items);
    }

    internal static WalletCredentialItemDto MapCredential(IssuedDocument d, DateTime now, string verifyBase) => new(
        d.Id,
        d.DocumentCode,
        d.Title,
        d.Category.ToString(),
        d.RecipientName,
        d.Organization.Name,
        d.Organization.Slug,
        d.Organization.TrustTier.ToString(),
        d.Organization.DnsVerifiedAtUtc.HasValue ? d.Organization.WebsiteDomain : null,
        d.IssuedAtUtc,
        d.ExpiresAtUtc,
        d.ExpiresAtUtc.HasValue && d.ExpiresAtUtc.Value <= now,
        d.IsPublicInWallet,
        $"{verifyBase}/{d.DocumentCode}");
}

// 4. Update Wallet Profile (slug, display name, public opt-in)
public sealed record UpdateWalletProfileCommand(
    string WalletEmail,
    string DisplayName,
    string? Headline,
    string PublicSlug,
    bool IsPublicProfileEnabled) : IRequest<WalletProfileDto>;

public sealed class UpdateWalletProfileCommandValidator : AbstractValidator<UpdateWalletProfileCommand>
{
    public UpdateWalletProfileCommandValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Headline).MaximumLength(300);
        RuleFor(x => x.PublicSlug)
            .NotEmpty()
            .MinimumLength(3)
            .MaximumLength(100)
            .Matches(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")
            .WithMessage("Public slug may only contain lowercase letters, numbers, and hyphens.");
    }
}

public sealed class UpdateWalletProfileCommandHandler(IApplicationDbContext dbContext)
    : IRequestHandler<UpdateWalletProfileCommand, WalletProfileDto>
{
    public async Task<WalletProfileDto> Handle(UpdateWalletProfileCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.WalletEmail);
        var profile = await dbContext.RecipientWalletProfiles
            .FirstOrDefaultAsync(p => p.NormalizedEmail == normalizedEmail, cancellationToken)
            ?? throw new NotFoundAppException("Recipient wallet profile not found.");

        var normalizedSlug = TextNormalizer.NormalizeSlug(request.PublicSlug);
        var slugTaken = await dbContext.RecipientWalletProfiles
            .AnyAsync(p => p.PublicSlug == normalizedSlug && p.Id != profile.Id, cancellationToken);

        if (slugTaken)
        {
            throw new ConflictAppException("This portfolio URL slug is already in use.", "wallet_slug_conflict");
        }

        profile.DisplayName = request.DisplayName.Trim();
        profile.Headline = string.IsNullOrWhiteSpace(request.Headline) ? null : request.Headline.Trim();
        profile.PublicSlug = normalizedSlug;
        profile.IsPublicProfileEnabled = request.IsPublicProfileEnabled;

        await dbContext.SaveChangesAsync(cancellationToken);
        return VerifyWalletOtpCommandHandler.MapProfile(profile);
    }
}

// 5. Toggle Per-Document Visibility inside Wallet (strict ownership check)
public sealed record ToggleWalletDocumentVisibilityCommand(
    string WalletEmail,
    Guid DocumentId,
    bool IsPublicInWallet) : IRequest<WalletCredentialItemDto>;

public sealed class ToggleWalletDocumentVisibilityCommandHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<ToggleWalletDocumentVisibilityCommand, WalletCredentialItemDto>
{
    public async Task<WalletCredentialItemDto> Handle(
        ToggleWalletDocumentVisibilityCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.WalletEmail);
        var doc = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(d => d.Organization)
            .FirstOrDefaultAsync(
                d => d.Id == request.DocumentId &&
                     d.NormalizedRecipientEmail == normalizedEmail &&
                     d.Status == DocumentStatus.Issued,
                cancellationToken)
            ?? throw new NotFoundAppException("Credential not found in your wallet.");

        doc.IsPublicInWallet = request.IsPublicInWallet;
        await dbContext.SaveChangesAsync(cancellationToken);

        return GetMyWalletQueryHandler.MapCredential(
            doc,
            dateTimeProvider.UtcNowMicrosecondPrecision,
            brandOptions.Value.VerifyBaseUrl.TrimEnd('/'));
    }
}

// 6. Public Portfolio (/u/:slug)
public sealed record GetPublicWalletPortfolioQuery(string Slug) : IRequest<PublicWalletPortfolioResponse>;

public sealed class GetPublicWalletPortfolioQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetPublicWalletPortfolioQuery, PublicWalletPortfolioResponse>
{
    public async Task<PublicWalletPortfolioResponse> Handle(
        GetPublicWalletPortfolioQuery request,
        CancellationToken cancellationToken)
    {
        var slug = TextNormalizer.NormalizeSlug(request.Slug);
        var profile = await dbContext.RecipientWalletProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PublicSlug == slug && p.IsPublicProfileEnabled, cancellationToken)
            ?? throw new NotFoundAppException("Public credential portfolio not found.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var verifyBase = brandOptions.Value.VerifyBaseUrl.TrimEnd('/');

        var docs = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .Where(d =>
                d.NormalizedRecipientEmail == profile.NormalizedEmail &&
                d.Status == DocumentStatus.Issued &&
                d.IsPublicInWallet)
            .OrderByDescending(d => d.IssuedAtUtc ?? d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var items = docs.Select(d => GetMyWalletQueryHandler.MapCredential(d, now, verifyBase)).ToList();

        return new PublicWalletPortfolioResponse(
            profile.PublicSlug,
            profile.DisplayName,
            profile.Headline,
            items.Count,
            items);
    }
}
