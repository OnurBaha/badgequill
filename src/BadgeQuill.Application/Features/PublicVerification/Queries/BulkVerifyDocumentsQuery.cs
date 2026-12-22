using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.PublicVerification.Queries;

public sealed record BulkVerificationItemDto(
    string DocumentCode,
    string VerificationStatus,
    bool IsIntegrityValid,
    string? Title,
    string? Category,
    string? RecipientName,
    string? IssuerName,
    string? IssuerTrustTier,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    string? VerifyUrl);

public sealed record BulkVerificationResponse(
    int TotalRequested,
    int ValidCount,
    int ExpiredCount,
    int RevokedCount,
    int TamperedCount,
    int NotFoundCount,
    DateTime VerifiedAtUtc,
    IReadOnlyList<BulkVerificationItemDto> Results);

public sealed record BulkVerifyDocumentsQuery(IReadOnlyList<string> Codes)
    : IRequest<BulkVerificationResponse>;

public sealed class BulkVerifyDocumentsQueryValidator : AbstractValidator<BulkVerifyDocumentsQuery>
{
    public BulkVerifyDocumentsQueryValidator()
    {
        RuleFor(x => x.Codes)
            .NotNull()
            .Must(c => c.Count >= 1 && c.Count <= 500)
            .WithMessage("Provide between 1 and 500 verification codes per bulk check.");
    }
}

public sealed class BulkVerifyDocumentsQueryHandler(
    IApplicationDbContext dbContext,
    IDocumentCryptoService cryptoService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<BulkVerifyDocumentsQuery, BulkVerificationResponse>
{
    public async Task<BulkVerificationResponse> Handle(
        BulkVerifyDocumentsQuery request,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var normalizedOrder = request.Codes
            .Select(c => (c ?? string.Empty).Trim().ToUpperInvariant())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.Ordinal)
            .Take(500)
            .ToList();

        if (normalizedOrder.Count == 0)
        {
            return new BulkVerificationResponse(0, 0, 0, 0, 0, 0, now, []);
        }

        // Single batched SQL query across all requested codes (zero N+1)
        var documents = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .Where(d => normalizedOrder.Contains(d.DocumentCode) &&
                        (d.Status == DocumentStatus.Issued || d.Status == DocumentStatus.Revoked))
            .ToDictionaryAsync(d => d.DocumentCode, StringComparer.Ordinal, cancellationToken);

        var verifyBase = brandOptions.Value.VerifyBaseUrl.TrimEnd('/');
        var results = new List<BulkVerificationItemDto>(normalizedOrder.Count);
        int valid = 0, expired = 0, revoked = 0, tampered = 0, notFound = 0;

        foreach (var code in normalizedOrder)
        {
            if (!documents.TryGetValue(code, out var doc))
            {
                notFound++;
                results.Add(new BulkVerificationItemDto(
                    code,
                    nameof(VerificationResultStatus.NotFound),
                    false,
                    null, null, null, null, null, null, null, null, null));
                continue;
            }

            var cryptoCheck = cryptoService.VerifyDocumentIntegrity(doc, doc.Organization);
            VerificationResultStatus status;
            if (!cryptoCheck.IsValid)
            {
                status = VerificationResultStatus.Tampered;
                tampered++;
            }
            else if (doc.Status == DocumentStatus.Revoked)
            {
                status = VerificationResultStatus.Revoked;
                revoked++;
            }
            else if (doc.ExpiresAtUtc.HasValue && doc.ExpiresAtUtc.Value <= now)
            {
                status = VerificationResultStatus.Expired;
                expired++;
            }
            else
            {
                status = VerificationResultStatus.Valid;
                valid++;
            }

            results.Add(new BulkVerificationItemDto(
                doc.DocumentCode,
                status.ToString(),
                cryptoCheck.IsValid,
                doc.Title,
                doc.Category.ToString(),
                doc.RecipientName,
                doc.Organization.Name,
                doc.Organization.TrustTier.ToString(),
                doc.IssuedAtUtc,
                doc.ExpiresAtUtc,
                doc.RevokedAtUtc,
                $"{verifyBase}/{doc.DocumentCode}"));
        }

        return new BulkVerificationResponse(
            normalizedOrder.Count,
            valid,
            expired,
            revoked,
            tampered,
            notFound,
            now,
            results);
    }
}
