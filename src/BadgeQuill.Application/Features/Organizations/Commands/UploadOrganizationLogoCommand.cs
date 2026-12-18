using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Commands;

public sealed record UploadOrganizationLogoCommand(
    Stream FileStream,
    string FileName,
    string? ClientIp = null) : IRequest<string>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UploadOrganizationLogoCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IBrandAssetStorageService assetStorage,
    IIpHashService ipHashService)
    : IRequestHandler<UploadOrganizationLogoCommand, string>
{
    public async Task<string> Handle(
        UploadOrganizationLogoCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var stored = await assetStorage.SaveImageAssetAsync(
            orgId,
            "logos",
            request.FileName,
            request.FileStream,
            cancellationToken);

        org.LogoPath = stored.StorageKey;

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "OrganizationLogoUpdated",
            EntityType = nameof(Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"logoPath":"{{stored.StorageKey}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return stored.StorageKey;
    }
}
