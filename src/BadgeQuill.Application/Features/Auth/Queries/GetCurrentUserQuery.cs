using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Auth.Queries;

public sealed record GetCurrentUserQuery : IRequest<CurrentUserDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles =>
    [
        UserRole.PlatformAdmin,
        UserRole.OrgAdmin,
        UserRole.Approver,
        UserRole.Issuer
    ];
}

public sealed class GetCurrentUserQueryHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext)
    : IRequestHandler<GetCurrentUserQuery, CurrentUserDto>
{
    public async Task<CurrentUserDto> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        var userId = tenantContext.UserId
            ?? throw new UnauthorizedAppException("Authenticated user context is missing.");

        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new CurrentUserDto(
                u.Id,
                u.FullName,
                u.Email,
                u.Role.ToString(),
                u.OrganizationId,
                u.Organization == null
                    ? null
                    : new OrganizationSummaryDto(
                        u.Organization.Id,
                        u.Organization.Name,
                        u.Organization.Slug,
                        u.Organization.WebsiteDomain,
                        u.Organization.TrustTier.ToString(),
                        u.Organization.DnsVerifiedAtUtc.HasValue,
                        u.Organization.DomainEmailVerifiedAtUtc.HasValue,
                        u.Organization.RequireApprovalWorkflow)))
            .FirstOrDefaultAsync(cancellationToken);

        return user ?? throw new UnauthorizedAppException("Authenticated account was not found or is inactive.");
    }
}
