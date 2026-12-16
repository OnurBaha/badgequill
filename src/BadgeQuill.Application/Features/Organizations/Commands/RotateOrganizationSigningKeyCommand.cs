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

public sealed record RotateOrganizationSigningKeyCommand(
    string BaseApiUrl,
    string? ClientIp = null) : IRequest<SigningKeyInfoDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class RotateOrganizationSigningKeyCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService)
    : IRequestHandler<RotateOrganizationSigningKeyCommand, SigningKeyInfoDto>
{
    public async Task<SigningKeyInfoDto> Handle(
        RotateOrganizationSigningKeyCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var generated = cryptoService.GenerateOrganizationKeyPair(org.Slug);
        org.ActiveSigningKeyId = generated.KeyId;
        org.Ed25519PublicKeyPem = generated.PublicKeyPem;
        org.Ed25519PrivateKeyEncrypted = generated.PrivateKeyEncrypted;

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "OrganizationSigningKeyRotated",
            EntityType = nameof(Domain.Entities.Organization),
            EntityId = orgId.ToString(),
            DetailsJson = $$"""{"keyId":"{{generated.KeyId}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var jwksUrl = $"{request.BaseApiUrl.TrimEnd('/')}/api/public/organizations/{org.Slug}/.well-known/jwks.json";

        return new SigningKeyInfoDto(
            generated.KeyId,
            generated.PublicKeyPem,
            generated.PublicKeyFingerprintSha256,
            jwksUrl);
    }
}
