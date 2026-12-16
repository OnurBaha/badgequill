using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.PublicVerification.Queries;

public sealed record GetVerifiableCredentialProofQuery(string DocumentCode, string BaseApiUrl)
    : IRequest<string>;

public sealed class GetVerifiableCredentialProofQueryHandler(
    IApplicationDbContext dbContext,
    IDocumentCryptoService cryptoService,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetVerifiableCredentialProofQuery, string>
{
    public async Task<string> Handle(
        GetVerifiableCredentialProofQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = request.DocumentCode.Trim().ToUpperInvariant();

        var document = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .FirstOrDefaultAsync(
                d => d.DocumentCode == normalizedCode &&
                     (d.Status == DocumentStatus.Issued || d.Status == DocumentStatus.Revoked),
                cancellationToken)
            ?? throw new NotFoundAppException("Verifiable document not found.");

        var verifyUrl = $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{document.DocumentCode}";
        var jwksUrl = $"{request.BaseApiUrl.TrimEnd('/')}/api/public/organizations/{document.Organization.Slug}/.well-known/jwks.json";

        return cryptoService.BuildVerifiableCredentialJson(document, document.Organization, verifyUrl, jwksUrl);
    }
}
