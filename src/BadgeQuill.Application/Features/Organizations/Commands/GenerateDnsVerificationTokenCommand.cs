using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Organizations.Commands;

public sealed record GenerateDnsVerificationTokenCommand(string? ClientIp = null)
    : IRequest<DnsTokenResponse>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GenerateDnsVerificationTokenCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GenerateDnsVerificationTokenCommand, DnsTokenResponse>
{
    public async Task<DnsTokenResponse> Handle(
        GenerateDnsVerificationTokenCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        if (string.IsNullOrWhiteSpace(org.WebsiteDomain))
        {
            throw new BusinessRuleAppException(
                "Configure your organization's website domain before generating a DNS TXT verification token.",
                "website_domain_required");
        }

        cryptoService.EnsureOrganizationSigningKey(org);

        var txtPrefix = brandOptions.Value.DnsTxtPrefix;
        if (string.IsNullOrWhiteSpace(org.DnsVerificationToken) || !org.DnsVerifiedAtUtc.HasValue)
        {
            var randomToken = CryptoTokenHelper.GenerateOpaqueToken(18);
            org.DnsVerificationToken = $"{txtPrefix}={randomToken}";
            org.DnsVerifiedAtUtc = null;
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "DnsVerificationTokenGenerated",
            EntityType = nameof(Domain.Entities.Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"domain":"{{org.WebsiteDomain}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new DnsTokenResponse(
            Domain: org.WebsiteDomain,
            RecordType: "TXT",
            HostApex: org.WebsiteDomain,
            HostSubdomain: $"_{txtPrefix}.{org.WebsiteDomain}",
            ExpectedTxtValue: org.DnsVerificationToken!,
            AlreadyVerified: org.DnsVerifiedAtUtc.HasValue);
    }
}
