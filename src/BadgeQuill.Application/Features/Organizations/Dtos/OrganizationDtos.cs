namespace BadgeQuill.Application.Features.Organizations.Dtos;

public sealed record OrganizationProfileDto(
    Guid Id,
    string Name,
    string Slug,
    string? LegalEntityName,
    string? TaxNumber,
    string? MersisNumber,
    string? WebsiteDomain,
    string? LogoPath,
    string PrimaryColor,
    string TrustTier,
    string? DnsVerificationToken,
    DateTime? DnsVerifiedAtUtc,
    DateTime? DomainEmailVerifiedAtUtc,
    DateTime? OfficiallyVerifiedAtUtc,
    bool RequireApprovalWorkflow,
    bool EnablePublicDirectory,
    string RenewalReminderDaysJson,
    string? ActiveSigningKeyId,
    string? PublicKeyFingerprintSha256,
    bool HasEd25519Key);

public sealed record DnsTokenResponse(
    string Domain,
    string RecordType,
    string HostApex,
    string HostSubdomain,
    string ExpectedTxtValue,
    bool AlreadyVerified);

public sealed record DnsVerificationResultDto(
    bool IsVerified,
    string Domain,
    string TrustTier,
    DateTime? VerifiedAtUtc,
    IReadOnlyList<string> ObservedTxtRecords,
    string? Message);

public sealed record SigningKeyInfoDto(
    string KeyId,
    string PublicKeyPem,
    string PublicKeyFingerprintSha256,
    string JwksUrl);

public sealed record KybRequestDto(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    string OrganizationSlug,
    string? WebsiteDomain,
    string LegalEntityName,
    string TaxNumber,
    string TaxOffice,
    string? MersisNumber,
    bool HasTaxCertificate,
    bool HasAuthorizationLetter,
    string Status,
    string? ReviewNote,
    DateTime? ReviewedAtUtc,
    DateTime CreatedAtUtc);
