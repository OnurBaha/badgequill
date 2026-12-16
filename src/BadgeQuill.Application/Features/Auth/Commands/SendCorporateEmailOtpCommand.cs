using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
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

public sealed record SendCorporateEmailOtpCommand(
    string CorporateEmail,
    string? ClientIp = null) : IRequest<OtpDispatchResponse>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class SendCorporateEmailOtpCommandValidator : AbstractValidator<SendCorporateEmailOtpCommand>
{
    public SendCorporateEmailOtpCommandValidator()
    {
        RuleFor(x => x.CorporateEmail)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(320)
            .Must(email => !FreeEmailBlocklist.IsFreeOrDisposableEmail(email))
            .WithMessage("Free or disposable email providers are not eligible for corporate domain verification.");
    }
}

public sealed class SendCorporateEmailOtpCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    IOptions<SecurityOptions> securityOptions)
    : IRequestHandler<SendCorporateEmailOtpCommand, OtpDispatchResponse>
{
    public async Task<OtpDispatchResponse> Handle(SendCorporateEmailOtpCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var organization = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        if (string.IsNullOrWhiteSpace(organization.WebsiteDomain))
        {
            throw new BusinessRuleAppException(
                "Configure your organization's website domain before requesting corporate email verification.",
                "website_domain_required");
        }

        var normalizedEmail = TextNormalizer.NormalizeEmail(request.CorporateEmail);
        var emailDomain = FreeEmailBlocklist.ExtractDomain(normalizedEmail);
        var orgDomain = TextNormalizer.NormalizeDomain(organization.WebsiteDomain);

        if (!string.Equals(emailDomain, orgDomain, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleAppException(
                $"Corporate email domain ('{emailDomain}') must match your organization website domain ('{orgDomain}').",
                "corporate_email_domain_mismatch");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        // Invalidate any previous unconsumed OTPs for this target email
        var previousActiveOtps = await dbContext.EmailVerificationOtps
            .Where(o =>
                o.NormalizedTargetEmail == normalizedEmail &&
                o.ConsumedAtUtc == null &&
                o.InvalidatedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var staleOtp in previousActiveOtps)
        {
            staleOtp.InvalidatedAtUtc = now;
        }

        var lifetimeMinutes = securityOptions.Value.OtpLifetimeMinutes > 0 ? securityOptions.Value.OtpLifetimeMinutes : 10;
        var maxAttempts = securityOptions.Value.OtpMaxAttempts > 0 ? securityOptions.Value.OtpMaxAttempts : 5;
        var expiresAtUtc = now.AddMinutes(lifetimeMinutes);
        var plainOtp = CryptoTokenHelper.GenerateNumericOtp(6);

        var otpEntity = new EmailVerificationOtp
        {
            Id = Guid.CreateVersion7(),
            OrganizationId = orgId,
            UserId = userId,
            TargetEmail = request.CorporateEmail,
            NormalizedTargetEmail = normalizedEmail,
            ExpiresAtUtc = expiresAtUtc,
            AttemptCount = 0
        };

        // Bind OTP hash to its unique entity ID + server secret pepper so 6-digit codes cannot be rainbow-tabled
        otpEntity.OtpHash = ipHashService.ComputeKeyedHash($"{otpEntity.Id:N}:{plainOtp}", "corporate-email-otp");

        dbContext.EmailVerificationOtps.Add(otpEntity);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "CorporateEmailOtpRequested",
            EntityType = nameof(Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"domain":"{{orgDomain}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        await emailService.SendCorporateOtpEmailAsync(
            normalizedEmail,
            organization.Name,
            plainOtp,
            lifetimeMinutes,
            cancellationToken);

        return new OtpDispatchResponse(AuthMappings.MaskEmail(normalizedEmail), expiresAtUtc, maxAttempts);
    }
}
