using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.PublicVerification.Dtos;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.PublicVerification.Queries;

public sealed record GetOrganizationJwksQuery(string OrganizationSlug) : IRequest<JwksResponse>;

public sealed class GetOrganizationJwksQueryHandler(
    IApplicationDbContext dbContext,
    IDocumentCryptoService cryptoService)
    : IRequestHandler<GetOrganizationJwksQuery, JwksResponse>
{
    public async Task<JwksResponse> Handle(
        GetOrganizationJwksQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedSlug = TextNormalizer.NormalizeSlug(request.OrganizationSlug);

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Slug == normalizedSlug, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        if (string.IsNullOrWhiteSpace(org.Ed25519PublicKeyPem) ||
            string.IsNullOrWhiteSpace(org.ActiveSigningKeyId))
        {
            return new JwksResponse([]);
        }

        var jwk = cryptoService.ExportPublicJwk(org);
        return new JwksResponse([jwk]);
    }
}
