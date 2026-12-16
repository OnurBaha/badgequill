using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.AdminKyb.Queries;

public sealed record GetKybRequestsQueueQuery(KybStatus? Status = null, int Page = 1, int PageSize = 20)
    : IRequest<IReadOnlyList<KybRequestDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.PlatformAdmin];
}

public sealed class GetKybRequestsQueueQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetKybRequestsQueueQuery, IReadOnlyList<KybRequestDto>>
{
    public async Task<IReadOnlyList<KybRequestDto>> Handle(
        GetKybRequestsQueueQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = dbContext.KybVerificationRequests.AsNoTracking();

        if (request.Status.HasValue)
        {
            query = query.Where(k => k.Status == request.Status.Value);
        }

        return await query
            .OrderByDescending(k => k.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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
            .ToListAsync(cancellationToken);
    }
}
