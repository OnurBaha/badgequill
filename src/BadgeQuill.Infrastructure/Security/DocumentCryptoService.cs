using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace BadgeQuill.Infrastructure.Security;

/// <summary>
/// Dual cryptographic signing and live tamper verification engine:
/// - Deterministic canonical sorted JSON (Unicode NFC + microsecond UTC timestamps)
/// - SHA-256 fingerprint + server HMAC-SHA256 (rotation-aware)
/// - Asymmetric Ed25519 signatures verifiable offline via RFC 8037 JWKS and W3C VC JSON-LD
/// - Dedicated StatusSignature preventing silent SQL revocation rollback
/// </summary>
public sealed class DocumentCryptoService(
    IOptions<CryptoOptions> cryptoOptions,
    IOptions<BrandOptions> brandOptions,
    ISecretProtector secretProtector,
    IDateTimeProvider dateTimeProvider) : IDocumentCryptoService
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true
    };

    public GeneratedEd25519KeyPair GenerateOrganizationKeyPair(string organizationSlug)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationSlug);

        var keyGen = new Ed25519KeyPairGenerator();
        keyGen.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var keyPair = keyGen.GenerateKeyPair();

        var privateKey = (Ed25519PrivateKeyParameters)keyPair.Private;
        var publicKey = (Ed25519PublicKeyParameters)keyPair.Public;

        var keyId = $"{organizationSlug}-{dateTimeProvider.UtcNow:yyyyMMdd}-{Guid.CreateVersion7().ToString("N")[..8]}";
        var spkiDer = SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(publicKey).GetEncoded();
        var publicKeyPem = new string(PemEncoding.Write("PUBLIC KEY", spkiDer));

        var privateKeyBase64 = Convert.ToBase64String(privateKey.GetEncoded());
        var encryptedPrivateKey = secretProtector.Protect(privateKeyBase64, BuildKeyPurpose(keyId));
        var fingerprint = ComputePublicKeyFingerprint(publicKeyPem);

        return new GeneratedEd25519KeyPair(keyId, publicKeyPem, encryptedPrivateKey, fingerprint);
    }

    public void EnsureOrganizationSigningKey(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        if (!string.IsNullOrWhiteSpace(organization.ActiveSigningKeyId) &&
            !string.IsNullOrWhiteSpace(organization.Ed25519PublicKeyPem) &&
            !string.IsNullOrWhiteSpace(organization.Ed25519PrivateKeyEncrypted))
        {
            return;
        }

        var generated = GenerateOrganizationKeyPair(organization.Slug);
        organization.ActiveSigningKeyId = generated.KeyId;
        organization.Ed25519PublicKeyPem = generated.PublicKeyPem;
        organization.Ed25519PrivateKeyEncrypted = generated.PrivateKeyEncrypted;
    }

    public DocumentSignatureBundle SignIssuedDocument(IssuedDocument document, Organization organization)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(organization);

        EnsureOrganizationSigningKey(organization);

        var contentPayload = CanonicalPayloadBuilder.BuildContentPayload(ToCanonicalContent(document));
        var payloadSha256 = CryptoTokenHelper.ComputeSha256Hex(contentPayload);

        var hmacKeyId = ResolveActiveHmacKeyId();
        var hmacKey = ResolveHmacKey(hmacKeyId);
        var hmacSignature = CryptoTokenHelper.ComputeHmacSha256Hex(contentPayload, hmacKey);

        var ed25519Signature = SignEd25519(
            contentPayload,
            organization.Ed25519PrivateKeyEncrypted!,
            organization.ActiveSigningKeyId!);

        var statusSignature = ComputeStatusSignatureWithKey(document, hmacKey);

        var compositeKeyId = $"{hmacKeyId}|{organization.ActiveSigningKeyId}";

        document.SigningKeyId = compositeKeyId;
        document.PayloadSha256 = payloadSha256;
        document.HmacSignature = hmacSignature;
        document.Ed25519Signature = ed25519Signature;
        document.StatusSignature = statusSignature;

        return new DocumentSignatureBundle(
            compositeKeyId,
            payloadSha256,
            hmacSignature,
            ed25519Signature,
            statusSignature);
    }

    public string ComputeStatusSignature(IssuedDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var hmacKeyId = ExtractHmacKeyId(document.SigningKeyId);
        var hmacKey = ResolveHmacKey(hmacKeyId);
        return ComputeStatusSignatureWithKey(document, hmacKey);
    }

    public DocumentIntegrityReport VerifyDocumentIntegrity(IssuedDocument document, Organization organization)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(organization);

        if (string.IsNullOrWhiteSpace(document.PayloadSha256) ||
            string.IsNullOrWhiteSpace(document.HmacSignature) ||
            string.IsNullOrWhiteSpace(document.Ed25519Signature) ||
            string.IsNullOrWhiteSpace(document.StatusSignature))
        {
            return new DocumentIntegrityReport(
                false, false, false, false, false,
                "Missing cryptographic signature fields on issued document.");
        }

        var contentPayload = CanonicalPayloadBuilder.BuildContentPayload(ToCanonicalContent(document));
        var computedSha256 = CryptoTokenHelper.ComputeSha256Hex(contentPayload);
        var contentHashMatches = CryptoTokenHelper.FixedTimeEqualsHex(computedSha256, document.PayloadSha256);

        var hmacKeyId = ExtractHmacKeyId(document.SigningKeyId);
        var hmacKey = ResolveHmacKey(hmacKeyId);

        var computedHmac = CryptoTokenHelper.ComputeHmacSha256Hex(contentPayload, hmacKey);
        var hmacValid = CryptoTokenHelper.FixedTimeEqualsHex(computedHmac, document.HmacSignature);

        var ed25519Valid = !string.IsNullOrWhiteSpace(organization.Ed25519PublicKeyPem) &&
            VerifyEd25519Offline(contentPayload, document.Ed25519Signature, organization.Ed25519PublicKeyPem);

        var computedStatusSig = ComputeStatusSignatureWithKey(document, hmacKey);
        var statusValid = CryptoTokenHelper.FixedTimeEqualsHex(computedStatusSig, document.StatusSignature);

        var allValid = contentHashMatches && hmacValid && ed25519Valid && statusValid;
        string? failureReason = null;

        if (!contentHashMatches)
        {
            failureReason = "Document content hash mismatch detected.";
        }
        else if (!hmacValid)
        {
            failureReason = "HMAC integrity signature verification failed.";
        }
        else if (!ed25519Valid)
        {
            failureReason = "Asymmetric Ed25519 issuer signature verification failed.";
        }
        else if (!statusValid)
        {
            failureReason = "Lifecycle status signature mismatch detected (possible unauthorized status modification).";
        }

        return new DocumentIntegrityReport(
            allValid,
            contentHashMatches,
            hmacValid,
            ed25519Valid,
            statusValid,
            failureReason);
    }

    public bool VerifyEd25519Offline(string canonicalPayload, string base64UrlSignature, string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(canonicalPayload) ||
            string.IsNullOrWhiteSpace(base64UrlSignature) ||
            string.IsNullOrWhiteSpace(publicKeyPem))
        {
            return false;
        }

        try
        {
            var publicKey = ParsePublicKeyPem(publicKeyPem);
            var messageBytes = Encoding.UTF8.GetBytes(canonicalPayload);
            var sigBytes = FromBase64Url(base64UrlSignature);

            var verifier = new Ed25519Signer();
            verifier.Init(false, publicKey);
            verifier.BlockUpdate(messageBytes, 0, messageBytes.Length);
            return verifier.VerifySignature(sigBytes);
        }
        catch
        {
            return false;
        }
    }

    public string ComputePublicKeyFingerprint(string publicKeyPem)
    {
        var publicKey = ParsePublicKeyPem(publicKeyPem);
        var raw32Bytes = publicKey.GetEncoded();
        var digest = SHA256.HashData(raw32Bytes);
        return Convert.ToHexStringLower(digest);
    }

    public Ed25519JwkDto ExportPublicJwk(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);

        if (string.IsNullOrWhiteSpace(organization.Ed25519PublicKeyPem) ||
            string.IsNullOrWhiteSpace(organization.ActiveSigningKeyId))
        {
            throw new InvalidOperationException("Organization does not have an active Ed25519 public key.");
        }

        var publicKey = ParsePublicKeyPem(organization.Ed25519PublicKeyPem);
        var raw32Bytes = publicKey.GetEncoded();

        return new Ed25519JwkDto(
            Kty: "OKP",
            Crv: "Ed25519",
            Kid: organization.ActiveSigningKeyId,
            Use: "sig",
            Alg: "EdDSA",
            X: ToBase64Url(raw32Bytes));
    }

    public string BuildVerifiableCredentialJson(
        IssuedDocument document,
        Organization organization,
        string verifyUrl,
        string jwksUrl)
    {
        var canonicalContent = CanonicalPayloadBuilder.BuildContentPayload(ToCanonicalContent(document));
        var metadataNode = JsonNode.Parse(CanonicalPayloadBuilder.NormalizeMetadataJson(document.MetadataJson))
            ?? new JsonObject();

        var issuerId = !string.IsNullOrWhiteSpace(organization.WebsiteDomain)
            ? $"https://{organization.WebsiteDomain}"
            : jwksUrl;

        var keyId = ExtractEd25519KeyId(document.SigningKeyId, organization.ActiveSigningKeyId);
        var verificationMethod = $"{jwksUrl}#{keyId}";

        var vc = new JsonObject
        {
            ["@context"] = new JsonArray
            {
                "https://www.w3.org/ns/credentials/v2",
                "https://purl.imsglobal.org/spec/ob/v3p0/context-3.0.3.json"
            },
            ["id"] = verifyUrl,
            ["type"] = new JsonArray { "VerifiableCredential", "OpenBadgeCredential" },
            ["name"] = document.Title,
            ["issuer"] = new JsonObject
            {
                ["id"] = issuerId,
                ["name"] = organization.Name,
                ["legalEntityName"] = organization.LegalEntityName,
                ["trustTier"] = organization.TrustTier.ToString(),
                ["verifiedDomain"] = organization.DnsVerifiedAtUtc.HasValue ? organization.WebsiteDomain : null,
                ["jwksUri"] = jwksUrl
            },
            ["validFrom"] = FormatIsoUtc(document.IssuedAtUtc),
            ["validUntil"] = FormatIsoUtc(document.ExpiresAtUtc),
            ["credentialSubject"] = new JsonObject
            {
                ["documentCode"] = document.DocumentCode,
                ["category"] = document.Category.ToString(),
                ["recipientName"] = document.RecipientName,
                ["title"] = document.Title,
                ["metadata"] = metadataNode
            },
            ["credentialStatus"] = new JsonObject
            {
                ["id"] = verifyUrl,
                ["type"] = $"{brandOptions.Value.BrandName}LiveStatusCheck",
                ["status"] = document.Status.ToString(),
                ["revokedAtUtc"] = FormatIsoUtc(document.RevokedAtUtc),
                ["revocationReason"] = document.RevocationReason
            },
            ["proof"] = new JsonObject
            {
                ["type"] = "DataIntegrityProof",
                ["cryptosuite"] = "eddsa-2022",
                ["created"] = FormatIsoUtc(document.IssuedAtUtc),
                ["proofPurpose"] = "assertionMethod",
                ["verificationMethod"] = verificationMethod,
                ["canonicalPayload"] = canonicalContent,
                ["payloadSha256"] = document.PayloadSha256,
                ["proofValue"] = document.Ed25519Signature,
                ["publicKeyPem"] = organization.Ed25519PublicKeyPem
            }
        };

        return vc.ToJsonString(PrettyJsonOptions);
    }

    private string SignEd25519(string canonicalPayload, string encryptedPrivateKey, string keyId)
    {
        var privateKeyBase64 = secretProtector.Unprotect(encryptedPrivateKey, BuildKeyPurpose(keyId));
        var privateKeyBytes = Convert.FromBase64String(privateKeyBase64);
        var privateKey = new Ed25519PrivateKeyParameters(privateKeyBytes, 0);

        var messageBytes = Encoding.UTF8.GetBytes(canonicalPayload);
        var signer = new Ed25519Signer();
        signer.Init(true, privateKey);
        signer.BlockUpdate(messageBytes, 0, messageBytes.Length);
        var sigBytes = signer.GenerateSignature();

        return ToBase64Url(sigBytes);
    }

    private static string ComputeStatusSignatureWithKey(IssuedDocument document, string hmacKey)
    {
        var statusPayload = CanonicalPayloadBuilder.BuildStatusPayload(new CanonicalStatusInput(
            document.Id,
            document.OrganizationId,
            document.Status.ToString(),
            document.RevokedAtUtc,
            document.RevocationReason));

        return CryptoTokenHelper.ComputeHmacSha256Hex(statusPayload, hmacKey);
    }

    private static CanonicalDocumentInput ToCanonicalContent(IssuedDocument document) => new(
        document.OrganizationId,
        document.DocumentCode,
        document.Category.ToString(),
        document.Title,
        document.RecipientName,
        document.RecipientEmail,
        document.IssuedAtUtc,
        document.ExpiresAtUtc,
        document.MetadataJson);

    private string ResolveActiveHmacKeyId() =>
        string.IsNullOrWhiteSpace(cryptoOptions.Value.ActiveHmacKeyId)
            ? "bq-hmac-v1"
            : cryptoOptions.Value.ActiveHmacKeyId;

    private string ResolveHmacKey(string keyId)
    {
        var opts = cryptoOptions.Value;
        if (string.Equals(keyId, ResolveActiveHmacKeyId(), StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(keyId))
        {
            if (string.IsNullOrWhiteSpace(opts.DocumentHmacKey) || Encoding.UTF8.GetByteCount(opts.DocumentHmacKey) < 32)
            {
                throw new InvalidOperationException("Crypto:DocumentHmacKey must be configured and at least 32 bytes.");
            }

            return opts.DocumentHmacKey;
        }

        if (opts.PreviousHmacKeys.TryGetValue(keyId, out var historicalKey) &&
            !string.IsNullOrWhiteSpace(historicalKey))
        {
            return historicalKey;
        }

        throw new InvalidOperationException($"Unknown HMAC signing key id '{keyId}'.");
    }

    private string ExtractHmacKeyId(string? compositeSigningKeyId)
    {
        if (string.IsNullOrWhiteSpace(compositeSigningKeyId))
        {
            return ResolveActiveHmacKeyId();
        }

        var separatorIndex = compositeSigningKeyId.IndexOf('|');
        return separatorIndex > 0 ? compositeSigningKeyId[..separatorIndex] : compositeSigningKeyId;
    }

    private static string ExtractEd25519KeyId(string? compositeSigningKeyId, string? fallbackKeyId)
    {
        if (!string.IsNullOrWhiteSpace(compositeSigningKeyId))
        {
            var separatorIndex = compositeSigningKeyId.IndexOf('|');
            if (separatorIndex >= 0 && separatorIndex < compositeSigningKeyId.Length - 1)
            {
                return compositeSigningKeyId[(separatorIndex + 1)..];
            }
        }

        return fallbackKeyId ?? "default";
    }

    private static string BuildKeyPurpose(string keyId) => $"org-ed25519-private:{keyId}";

    private static Ed25519PublicKeyParameters ParsePublicKeyPem(string pem)
    {
        if (!PemEncoding.TryFind(pem, out var fields))
        {
            throw new CryptographicException("Invalid Ed25519 PEM public key.");
        }

        var base64Data = pem.AsSpan(fields.Base64Data);
        var derBytes = Convert.FromBase64String(base64Data.ToString());
        return (Ed25519PublicKeyParameters)PublicKeyFactory.CreateKey(derBytes);
    }

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        var mod = padded.Length % 4;
        if (mod == 2) padded += "==";
        else if (mod == 3) padded += "=";
        return Convert.FromBase64String(padded);
    }

    private static string? FormatIsoUtc(DateTime? value) =>
        value.HasValue
            ? DateTimePrecision.TruncateToMicroseconds(value.Value)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture)
            : null;
}
