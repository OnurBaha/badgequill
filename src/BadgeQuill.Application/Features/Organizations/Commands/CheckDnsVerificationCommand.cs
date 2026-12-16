using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Commands;

public sealed record CheckDnsVerificationCommand(string? ClientIp = null)
    : IRequest<DnsVerificationResultDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CheckDnsVerificationCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDnsVerificationService dnsVerificationService,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<CheckDnsVerificationCommand, DnsVerificationResultDto>
{
    public async Task<DnsVerificationResultDto> Handle(
        CheckDnsVerificationCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        if (string.IsNullOrWhiteSpace(org.WebsiteDomain) || string.IsNullOrWhiteSpace(org.DnsVerificationToken))
        {
            throw new BusinessRuleAppException(
                "Generate a DNS TXT verification token first.",
                "dns_token_not_generated");
        }

        // Prevent two organizations from claiming the same verified domain
        var domainAlreadyOwned = await dbContext.Organizations
            .AsNoTracking()
            .AnyAsync(o =>
                o.Id != orgId &&
                o.WebsiteDomain == org.WebsiteDomain &&
                o.DnsVerifiedAtUtc != null,
                cancellationToken);

        if (domainAlreadyOwned)
        {
            throw new ConflictAppException(
                "This domain is already verified by another organization.",
                "domain_already_claimed");
        }

        var checkResult = await dnsVerificationService.VerifyTxtRecordAsync(
            org.WebsiteDomain,
            org.DnsVerificationToken,
            cancellationToken);

        if (!checkResult.IsVerified)
        {
            return new DnsVerificationResultDto(
                IsVerified: false,
                Domain: org.WebsiteDomain,
                TrustTier: org.TrustTier.ToString(),
                VerifiedAtUtc: org.DnsVerifiedAtUtc,
                ObservedTxtRecords: checkResult.ObservedTxtRecords,
                Message: checkResult.ErrorMessage ?? "Expected DNS TXT verification record was not found yet. DNS propagation can take a few minutes.");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        org.DnsVerifiedAtUtc = now;
        cryptoService.EnsureOrganizationSigningKey(org);

        // Promote to Tier 1 DomainVerified once both DNS TXT and corporate email OTP are confirmed
        if (org.DomainEmailVerifiedAtUtc.HasValue && org.TrustTier == TrustTier.Unverified)
        {
            org.TrustTier = TrustTier.DomainVerified;
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "DnsDomainVerified",
            EntityType = nameof(Domain.Entities.Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"domain":"{{org.WebsiteDomain}}","trustTier":"{{org.TrustTier}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new DnsVerificationResultDto(
            IsVerified: true,
            Domain: org.WebsiteDomain,
            TrustTier: org.TrustTier.ToString(),
            VerifiedAtUtc: now,
            ObservedTxtRecords: checkResult.ObservedTxtRecords,
            Message: "DNS TXT ownership verified successfully.");
    }
}
