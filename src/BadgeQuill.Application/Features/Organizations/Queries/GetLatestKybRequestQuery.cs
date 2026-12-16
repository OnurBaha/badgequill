using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Queries;

public sealed record GetLatestKybRequestQuery : IRequest<KybRequestDto?>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GetLatestKybRequestQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetLatestKybRequestQuery, KybRequestDto?>
{
    public async Task<KybRequestDto?> Handle(
        GetLatestKybRequestQuery request,
        CancellationToken cancellationToken)
    {
        return await dbContext.KybVerificationRequests
            .AsNoTracking()
            .OrderByDescending(k => k.CreatedAtUtc)
            .Select(k => new KybRequestDto(
                k.Id,
                k.OrganizationId,
                k.Organization.Name,
                k.Organization.Slug,
                k.Organization.WebsiteDomain,
                k.LegalEntityName,
                k.TaxNumber,
                k.TaxOffice,
                k.MersisNumber,
                !string.IsNullOrEmpty(k.TaxCertificateFilePath),
                !string.IsNullOrEmpty(k.AuthorizationLetterFilePath),
                k.Status.ToString(),
                k.ReviewNote,
                k.ReviewedAtUtc,
                k.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
