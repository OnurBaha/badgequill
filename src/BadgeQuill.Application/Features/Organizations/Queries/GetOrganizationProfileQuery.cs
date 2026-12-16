using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Queries;

public sealed record GetOrganizationProfileQuery : IRequest<OrganizationProfileDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles =>
        [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];

    public bool RequireOrganizationContext => true;
}

public sealed class GetOrganizationProfileQueryHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService)
    : IRequestHandler<GetOrganizationProfileQuery, OrganizationProfileDto>
{
    public async Task<OrganizationProfileDto> Handle(
        GetOrganizationProfileQuery request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var fingerprint = !string.IsNullOrWhiteSpace(org.Ed25519PublicKeyPem)
            ? cryptoService.ComputePublicKeyFingerprint(org.Ed25519PublicKeyPem)
            : null;

        return new OrganizationProfileDto(
            org.Id,
            org.Name,
            org.Slug,
            org.LegalEntityName,
            org.TaxNumber,
            org.MersisNumber,
            org.WebsiteDomain,
            org.LogoPath,
            org.PrimaryColor,
            org.TrustTier.ToString(),
            org.DnsVerificationToken,
            org.DnsVerifiedAtUtc,
            org.DomainEmailVerifiedAtUtc,
            org.OfficiallyVerifiedAtUtc,
            org.RequireApprovalWorkflow,
            org.EnablePublicDirectory,
            org.RenewalReminderDaysJson,
            org.ActiveSigningKeyId,
            fingerprint,
            !string.IsNullOrWhiteSpace(org.Ed25519PublicKeyPem));
    }
}
