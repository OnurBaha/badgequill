using BadgeQuill.Domain.Entities;

namespace BadgeQuill.Application.Abstractions;

public sealed record GeneratedEd25519KeyPair(
    string KeyId,
    string PublicKeyPem,
    string PrivateKeyEncrypted,
    string PublicKeyFingerprintSha256);

public sealed record DocumentSignatureBundle(
    string SigningKeyId,
    string PayloadSha256,
    string HmacSignature,
    string Ed25519Signature,
    string StatusSignature);

public sealed record DocumentIntegrityReport(
    bool IsValid,
    bool ContentHashMatches,
    bool HmacSignatureValid,
    bool Ed25519SignatureValid,
    bool StatusSignatureValid,
    string? FailureReason);

public sealed record Ed25519JwkDto(
    string Kty,
    string Crv,
    string Kid,
    string Use,
    string Alg,
    string X);

public interface IDocumentCryptoService
{
    GeneratedEd25519KeyPair GenerateOrganizationKeyPair(string organizationSlug);
    void EnsureOrganizationSigningKey(Organization organization);

    DocumentSignatureBundle SignIssuedDocument(IssuedDocument document, Organization organization);
    string ComputeStatusSignature(IssuedDocument document);

    DocumentIntegrityReport VerifyDocumentIntegrity(IssuedDocument document, Organization organization);
    bool VerifyEd25519Offline(string canonicalPayload, string base64UrlSignature, string publicKeyPem);

    string ComputePublicKeyFingerprint(string publicKeyPem);
    Ed25519JwkDto ExportPublicJwk(Organization organization);
    string BuildVerifiableCredentialJson(IssuedDocument document, Organization organization, string verifyUrl, string jwksUrl);
}

public interface IDocumentCodeGenerator
{
    string GenerateDocumentCode(int? year = null);
}
