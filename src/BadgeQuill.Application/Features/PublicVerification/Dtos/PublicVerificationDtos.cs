using System.Text.Json;
using BadgeQuill.Application.Abstractions;

namespace BadgeQuill.Application.Features.PublicVerification.Dtos;

public sealed record PublicVerificationResponse(
    string DocumentCode,
    string VerificationStatus,
    bool IsIntegrityValid,
    string? IntegrityFailureReason,
    PublicDocumentDetailsDto? Document,
    PublicIssuerDto? Issuer,
    IntegrityProofDto? CryptographicProof,
    RenewalChainDto? RenewalChain,
    long HumanVerificationCount,
    DateTime VerifiedAtUtc);

public sealed record PublicDocumentDetailsDto(
    string Title,
    string Category,
    string RecipientName,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string LifecycleStatus,
    DateTime? RevokedAtUtc,
    string? RevocationReason,
    JsonElement Metadata,
    string VerifyUrl,
    string ProofJsonUrl);

public sealed record PublicIssuerDto(
    string Name,
    string Slug,
    string? LegalEntityName,
    string? WebsiteDomain,
    string? LogoPath,
    string PrimaryColor,
    string TrustTier,
    bool DnsVerified,
    bool DomainEmailVerified,
    DateTime? OfficiallyVerifiedAtUtc,
    string JwksUrl);

public sealed record IntegrityProofDto(
    string? SigningKeyId,
    string? PayloadSha256,
    bool ContentHashMatches,
    bool HmacSignatureValid,
    bool Ed25519SignatureValid,
    bool StatusSignatureValid,
    string? Ed25519PublicKeyFingerprint,
    string SignatureAlgorithms);

public sealed record RenewalChainDto(
    string? RenewedFromDocumentCode,
    string? SupersededByDocumentCode);

public sealed record JwksResponse(
    IReadOnlyList<Ed25519JwkDto> Keys);

public sealed record LiveBadgeResult(
    string DocumentCode,
    string VerificationStatus,
    string IssuerName,
    string Title,
    string VerifyUrl,
    string SvgMarkup);
