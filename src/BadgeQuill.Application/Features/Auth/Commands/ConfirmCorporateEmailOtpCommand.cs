using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Auth.Commands;

public sealed record ConfirmCorporateEmailOtpCommand(
    string CorporateEmail,
    string OtpCode,
    string? ClientIp = null) : IRequest<CorporateEmailConfirmedResponse>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class ConfirmCorporateEmailOtpCommandValidator : AbstractValidator<ConfirmCorporateEmailOtpCommand>
{
    public ConfirmCorporateEmailOtpCommandValidator()
    {
        RuleFor(x => x.CorporateEmail).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.OtpCode)
            .NotEmpty()
            .Length(6)
            .Matches("^[0-9]{6}$")
            .WithMessage("Verification code must be a 6-digit number.");
    }
}

public sealed class ConfirmCorporateEmailOtpCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<SecurityOptions> securityOptions)
    : IRequestHandler<ConfirmCorporateEmailOtpCommand, CorporateEmailConfirmedResponse>
{
    public async Task<CorporateEmailConfirmedResponse> Handle(
        ConfirmCorporateEmailOtpCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.CorporateEmail);
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var maxAttempts = securityOptions.Value.OtpMaxAttempts > 0 ? securityOptions.Value.OtpMaxAttempts : 5;

        var activeOtp = await dbContext.EmailVerificationOtps
            .Where(o =>
                o.NormalizedTargetEmail == normalizedEmail &&
                o.ConsumedAtUtc == null &&
                o.InvalidatedAtUtc == null)
            .OrderByDescending(o => o.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleAppException("No active verification code was found. Please request a new code.", "otp_not_found");

        if (activeOtp.ExpiresAtUtc <= now)
        {
            activeOtp.InvalidatedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleAppException("Verification code has expired. Please request a new code.", "otp_expired");
        }

        if (activeOtp.AttemptCount >= maxAttempts)
        {
            activeOtp.InvalidatedAtUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleAppException("Maximum verification attempts exceeded. Please request a new code.", "otp_locked");
        }

        var verified = ipHashService.VerifyKeyedHash(
            $"{activeOtp.Id:N}:{request.OtpCode.Trim()}",
            "corporate-email-otp",
            activeOtp.OtpHash);

        if (!verified)
        {
            activeOtp.AttemptCount++;
            if (activeOtp.AttemptCount >= maxAttempts)
            {
                activeOtp.InvalidatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            var remaining = Math.Max(0, maxAttempts - activeOtp.AttemptCount);
            throw new BusinessRuleAppException(
                remaining > 0
                    ? $"Invalid verification code. {remaining} attempt(s) remaining."
                    : "Maximum verification attempts exceeded. Please request a new code.",
                remaining > 0 ? "otp_invalid" : "otp_locked");
        }

        activeOtp.ConsumedAtUtc = now;

        var organization = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        organization.DomainEmailVerifiedAtUtc = now;

        // Auto-promote to Tier 1 DomainVerified if DNS TXT ownership is already confirmed
        if (organization.DnsVerifiedAtUtc.HasValue && organization.TrustTier == TrustTier.Unverified)
        {
            organization.TrustTier = TrustTier.DomainVerified;
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "CorporateEmailVerified",
            EntityType = nameof(Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"trustTier":"{{organization.TrustTier}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new CorporateEmailConfirmedResponse(normalizedEmail, now, organization.TrustTier.ToString());
    }
}
