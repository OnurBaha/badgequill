using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.PublicVerification.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.PublicVerification.Queries;

public sealed record VerifyDocumentQuery(
    string DocumentCode,
    string BaseApiUrl,
    VerificationSource Source = VerificationSource.DirectLink,
    string? ClientIp = null,
    string? UserAgent = null,
    bool RecordLog = true) : IRequest<PublicVerificationResponse>;

public sealed class VerifyDocumentQueryHandler(
    IApplicationDbContext dbContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions,
    IWebhookEventEnqueuer? webhookEnqueuer = null)
    : IRequestHandler<VerifyDocumentQuery, PublicVerificationResponse>
{
    public async Task<PublicVerificationResponse> Handle(
        VerifyDocumentQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = request.DocumentCode.Trim().ToUpperInvariant();
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var isBot = BotDetector.IsBotUserAgent(request.UserAgent);
        var ipHmac = ipHashService.HashIpAddress(request.ClientIp);

        var document = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .Include(d => d.RenewedFromDocument)
            .FirstOrDefaultAsync(d => d.DocumentCode == normalizedCode, cancellationToken);

        // Hide Draft, PendingApproval, and Rejected records from public verification
        var isPubliclyIssued = document is not null &&
            document.Status is DocumentStatus.Issued or DocumentStatus.Revoked;

        if (!isPubliclyIssued || document is null)
        {
            if (request.RecordLog)
            {
                await RecordVerificationLogAsync(
                    null,
                    null,
                    normalizedCode,
                    VerificationResultStatus.NotFound,
                    now,
                    ipHmac,
                    request.UserAgent,
                    request.Source,
                    isBot,
                    cancellationToken);
            }

            return new PublicVerificationResponse(
                DocumentCode: normalizedCode,
                VerificationStatus: nameof(VerificationResultStatus.NotFound),
                IsIntegrityValid: false,
                IntegrityFailureReason: null,
                Document: null,
                Issuer: null,
                CryptographicProof: null,
                RenewalChain: null,
                HumanVerificationCount: 0,
                VerifiedAtUtc: now);
        }

        // LIVE cryptographic re-verification against the database row
        var integrity = cryptoService.VerifyDocumentIntegrity(document, document.Organization);

        VerificationResultStatus resultStatus;
        if (!integrity.IsValid)
        {
            resultStatus = VerificationResultStatus.Tampered;
        }
        else if (document.Status == DocumentStatus.Revoked)
        {
            resultStatus = VerificationResultStatus.Revoked;
        }
        else if (document.ExpiresAtUtc.HasValue && document.ExpiresAtUtc.Value <= now)
        {
            resultStatus = VerificationResultStatus.Expired;
        }
        else
        {
            resultStatus = VerificationResultStatus.Valid;
        }

        if (request.RecordLog)
        {
            if (!isBot && webhookEnqueuer is not null)
            {
                await webhookEnqueuer.EnqueueEventAsync(
                    document.OrganizationId,
                    WebhookEventTypes.DocumentVerified,
                    new
                    {
                        documentId = document.Id,
                        documentCode = document.DocumentCode,
                        resultStatus = resultStatus.ToString(),
                        source = request.Source.ToString(),
                        verifiedAtUtc = now
                    },
                    cancellationToken);
            }

            await RecordVerificationLogAsync(
                document.Id,
                document.OrganizationId,
                normalizedCode,
                resultStatus,
                now,
                ipHmac,
                request.UserAgent,
                request.Source,
                isBot,
                cancellationToken);
        }

        // Compute human verification count directly from VerificationLogs (zero hot-row UPDATE on IssuedDocuments)
        var humanCount = await dbContext.VerificationLogs
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .LongCountAsync(
                v => v.IssuedDocumentId == document.Id && !v.IsBotSuspected,
                cancellationToken);

        // Check if this document has been superseded by a newer issued renewal
        var supersededByCode = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Where(d => d.RenewedFromDocumentId == document.Id && d.Status == DocumentStatus.Issued)
            .OrderByDescending(d => d.IssuedAtUtc)
            .Select(d => d.DocumentCode)
            .FirstOrDefaultAsync(cancellationToken);

        var verifyUrl = $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{document.DocumentCode}";
        var baseApi = request.BaseApiUrl.TrimEnd('/');
        var proofUrl = $"{baseApi}/api/public/verify/{document.DocumentCode}/proof.json";
        var jwksUrl = $"{baseApi}/api/public/organizations/{document.Organization.Slug}/.well-known/jwks.json";

        var publicKeyFingerprint = !string.IsNullOrWhiteSpace(document.Organization.Ed25519PublicKeyPem)
            ? cryptoService.ComputePublicKeyFingerprint(document.Organization.Ed25519PublicKeyPem)
            : null;

        using var metadataDoc = JsonDocument.Parse(
            string.IsNullOrWhiteSpace(document.MetadataJson) ? "{}" : document.MetadataJson);

        return new PublicVerificationResponse(
            DocumentCode: document.DocumentCode,
            VerificationStatus: resultStatus.ToString(),
            IsIntegrityValid: integrity.IsValid,
            IntegrityFailureReason: integrity.FailureReason,
            Document: new PublicDocumentDetailsDto(
                Title: document.Title,
                Category: document.Category.ToString(),
                RecipientName: document.RecipientName,
                IssuedAtUtc: document.IssuedAtUtc,
                ExpiresAtUtc: document.ExpiresAtUtc,
                LifecycleStatus: document.Status.ToString(),
                RevokedAtUtc: document.RevokedAtUtc,
                RevocationReason: document.RevocationReason,
                Metadata: metadataDoc.RootElement.Clone(),
                VerifyUrl: verifyUrl,
                ProofJsonUrl: proofUrl),
            Issuer: new PublicIssuerDto(
                Name: document.Organization.Name,
                Slug: document.Organization.Slug,
                LegalEntityName: document.Organization.LegalEntityName,
                WebsiteDomain: document.Organization.DnsVerifiedAtUtc.HasValue ? document.Organization.WebsiteDomain : null,
                LogoPath: document.Organization.LogoPath,
                PrimaryColor: document.Organization.PrimaryColor,
                TrustTier: document.Organization.TrustTier.ToString(),
                DnsVerified: document.Organization.DnsVerifiedAtUtc.HasValue,
                DomainEmailVerified: document.Organization.DomainEmailVerifiedAtUtc.HasValue,
                OfficiallyVerifiedAtUtc: document.Organization.OfficiallyVerifiedAtUtc,
                JwksUrl: jwksUrl),
            CryptographicProof: new IntegrityProofDto(
                SigningKeyId: document.SigningKeyId,
                PayloadSha256: document.PayloadSha256,
                ContentHashMatches: integrity.ContentHashMatches,
                HmacSignatureValid: integrity.HmacSignatureValid,
                Ed25519SignatureValid: integrity.Ed25519SignatureValid,
                StatusSignatureValid: integrity.StatusSignatureValid,
                Ed25519PublicKeyFingerprint: publicKeyFingerprint,
                SignatureAlgorithms: "SHA-256 + HMAC-SHA256 + Ed25519 (EdDSA)"),
            RenewalChain: document.RenewedFromDocument is not null || supersededByCode is not null
                ? new RenewalChainDto(document.RenewedFromDocument?.DocumentCode, supersededByCode)
                : null,
            HumanVerificationCount: humanCount,
            VerifiedAtUtc: now);
    }

    private async Task RecordVerificationLogAsync(
        Guid? documentId,
        Guid? organizationId,
        string attemptedCode,
        VerificationResultStatus status,
        DateTime now,
        string? ipHmac,
        string? userAgent,
        VerificationSource source,
        bool isBot,
        CancellationToken cancellationToken)
    {
        var trimmedUa = string.IsNullOrWhiteSpace(userAgent)
            ? null
            : (userAgent.Length > 512 ? userAgent[..512] : userAgent);

        dbContext.VerificationLogs.Add(new VerificationLog
        {
            IssuedDocumentId = documentId,
            OrganizationId = organizationId,
            AttemptedCode = attemptedCode.Length > 64 ? attemptedCode[..64] : attemptedCode,
            VerifiedAtUtc = now,
            ResultStatus = status,
            VerifierIpHmac = ipHmac,
            UserAgent = trimmedUa,
            Source = source,
            IsBotSuspected = isBot
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
