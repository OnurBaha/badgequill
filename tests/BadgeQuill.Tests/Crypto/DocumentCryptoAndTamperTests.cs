using System.Security.Cryptography;
using System.Text.Json;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Core.Validation;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Crypto;

public sealed class DocumentCryptoAndTamperTests
{
    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "UnitTest_BadgeQuill_DocumentHmacKey_AtLeast32Bytes!",
        MasterEncryptionKeyBase64 = Convert.ToBase64String(new byte[32]
        {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32
        })
    });

    private static readonly IOptions<BrandOptions> BrandOpts = Options.Create(new BrandOptions
    {
        BrandName = BrandDefaults.BrandName,
        CodePrefix = BrandDefaults.CodePrefix,
        VerifyBaseUrl = BrandDefaults.VerifyBaseUrl,
        DnsTxtPrefix = BrandDefaults.DnsTxtPrefix
    });

    private static DocumentCryptoService CreateCryptoService()
    {
        var protector = new AesGcmSecretProtector(CryptoOpts);
        return new DocumentCryptoService(CryptoOpts, BrandOpts, protector, new FixedClock());
    }

    [Theory]
    [InlineData("4810058590", true)]
    [InlineData("3250566851", true)]
    [InlineData("4810058591", false)] // bad checksum digit
    [InlineData("0000000000", false)]
    [InlineData("123456789", false)]  // 9 digits
    [InlineData("481005859A", false)] // non-digit
    [InlineData("", false)]
    public void TurkishVknValidator_VerifiesOfficialChecksumMath(string vkn, bool expectedValid)
    {
        Assert.Equal(expectedValid, TurkishVknValidator.IsValid(vkn));
    }

    [Fact]
    public void CrockfordCodeGenerator_ProducesExpectedFormat_WithoutAmbiguousCharacters()
    {
        var code = CrockfordCodeGenerator.Generate("BQ", 2026);

        Assert.StartsWith("BQ-2026-", code);
        var suffix = code["BQ-2026-".Length..];
        Assert.Equal(8, suffix.Length);
        Assert.DoesNotContain('I', suffix);
        Assert.DoesNotContain('L', suffix);
        Assert.DoesNotContain('O', suffix);
        Assert.DoesNotContain('U', suffix);
    }

    [Fact]
    public void CanonicalPayloadBuilder_IsDeterministicAcrossJsonKeyOrderUnicodeAndSubMicrosecondTicks()
    {
        var orgId = Guid.CreateVersion7();
        var baseTime = new DateTime(2026, 12, 16, 15, 30, 45, DateTimeKind.Utc);
        var timeWithSubMicro = new DateTime(baseTime.Ticks + 123_4567, DateTimeKind.Utc);
        var timeTruncated = new DateTime(baseTime.Ticks + 123_4560, DateTimeKind.Utc);

        var payload1 = CanonicalPayloadBuilder.BuildContentPayload(new CanonicalDocumentInput(
            orgId,
            "BQ-2026-ABCD1234",
            "Certificate",
            "Go\u0308kc\u0327e Eg\u0306itim",
            "Go\u0308kc\u0327e Yılmaz",
            "GOKCE@Example.com",
            timeWithSubMicro,
            null,
            """{"zKey":"val","aKey":42,"nested":{"b":2,"a":1}}"""));

        var payload2 = CanonicalPayloadBuilder.BuildContentPayload(new CanonicalDocumentInput(
            orgId,
            "BQ-2026-ABCD1234",
            "Certificate",
            "Gökçe Eğitim",
            "Gökçe Yılmaz",
            "gokce@example.com",
            timeTruncated,
            null,
            """{"nested":{"a":1,"b":2},"aKey":42,"zKey":"val"}"""));

        Assert.Equal(payload1, payload2);
        Assert.Equal(CryptoTokenHelper.ComputeSha256Hex(payload1), CryptoTokenHelper.ComputeSha256Hex(payload2));
    }

    [Fact]
    public void CanonicalPayloadBuilder_ResistsDelimiterInjectionAttacks()
    {
        var orgId = Guid.CreateVersion7();
        var issued = new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);

        var a = CanonicalPayloadBuilder.BuildContentPayload(new CanonicalDocumentInput(
            orgId, "BQ-2026-11111111", "Certificate", "Title", "Ali|x@y.com", null, issued, null, "{}"));

        var b = CanonicalPayloadBuilder.BuildContentPayload(new CanonicalDocumentInput(
            orgId, "BQ-2026-11111111", "Certificate", "Title", "Ali", "x@y.com", issued, null, "{}"));

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void AesGcmSecretProtector_RoundTripsSecret_AndRejectsWrongPurposeOrTampering()
    {
        var protector = new AesGcmSecretProtector(CryptoOpts);
        var encrypted = protector.Protect("super-secret-ed25519-key", "org-ed25519:key1");

        Assert.StartsWith("v1:", encrypted);
        Assert.Equal("super-secret-ed25519-key", protector.Unprotect(encrypted, "org-ed25519:key1"));

        // Purpose mismatch (AAD failure) must fail authentication
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(encrypted, "webhook-secret:wh1"));

        // Mutating 1 byte of ciphertext must fail authentication
        var bytes = Convert.FromBase64String(encrypted["v1:".Length..]);
        bytes[^1] ^= 0xFF;
        var tampered = "v1:" + Convert.ToBase64String(bytes);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(tampered, "org-ed25519:key1"));
    }

    [Fact]
    public void DualSigning_VerifiesLiveAndOffline_AndDetectsContentOrSqlUnRevocationTampering()
    {
        var crypto = CreateCryptoService();
        var org = new Organization
        {
            Name = "Kalibre Akademi",
            Slug = "kalibre-akademi",
            WebsiteDomain = "kalibreakademi.com",
            DnsVerifiedAtUtc = DateTime.UtcNow,
            TrustTier = TrustTier.OfficiallyVerified
        };

        var doc = new IssuedDocument
        {
            OrganizationId = org.Id,
            DocumentCode = "BQ-2026-K9X4P2M7",
            Category = DocumentCategory.Certificate,
            Title = ".NET 10 Architecture Mastery",
            RecipientName = "Ahmet Emre Çelik",
            RecipientEmail = "ahmet@example.com",
            IssuedAtUtc = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc),
            Status = DocumentStatus.Issued,
            MetadataJson = """{"courseHours":48,"grade":"A+"}"""
        };

        // 1. Sign document (generates org Ed25519 keypair + SHA-256 + HMAC + Ed25519 + StatusSignature)
        crypto.SignIssuedDocument(doc, org);

        var initialReport = crypto.VerifyDocumentIntegrity(doc, org);
        Assert.True(initialReport.IsValid);
        Assert.True(initialReport.ContentHashMatches);
        Assert.True(initialReport.HmacSignatureValid);
        Assert.True(initialReport.Ed25519SignatureValid);
        Assert.True(initialReport.StatusSignatureValid);

        // 2. Verify W3C Verifiable Credential JSON-LD + Offline Ed25519 + RFC 8037 JWK
        var jwk = crypto.ExportPublicJwk(org);
        Assert.Equal("OKP", jwk.Kty);
        Assert.Equal("Ed25519", jwk.Crv);
        Assert.Equal("EdDSA", jwk.Alg);
        Assert.NotEmpty(jwk.X);

        var vcJson = crypto.BuildVerifiableCredentialJson(
            doc,
            org,
            "https://verify.badgequill.com/BQ-2026-K9X4P2M7",
            "https://api.badgequill.com/api/public/organizations/kalibre-akademi/.well-known/jwks.json");

        using var vcDoc = JsonDocument.Parse(vcJson);
        var proof = vcDoc.RootElement.GetProperty("proof");
        var canonicalFromProof = proof.GetProperty("canonicalPayload").GetString()!;
        var sigFromProof = proof.GetProperty("proofValue").GetString()!;
        var pubKeyPemFromProof = proof.GetProperty("publicKeyPem").GetString()!;

        Assert.True(crypto.VerifyEd25519Offline(canonicalFromProof, sigFromProof, pubKeyPemFromProof));

        // 3. Content tamper attack: attacker mutates RecipientName in PostgreSQL
        doc.RecipientName = "Sahte İsim";
        var contentTamper = crypto.VerifyDocumentIntegrity(doc, org);
        Assert.False(contentTamper.IsValid);
        Assert.False(contentTamper.ContentHashMatches);
        Assert.False(contentTamper.HmacSignatureValid);
        Assert.False(contentTamper.Ed25519SignatureValid);

        // Restore content & legitimately revoke document (updating StatusSignature)
        doc.RecipientName = "Ahmet Emre Çelik";
        doc.Status = DocumentStatus.Revoked;
        doc.RevokedAtUtc = new DateTime(2026, 12, 16, 13, 0, 0, DateTimeKind.Utc);
        doc.RevocationReason = "Fraudulent attendance";
        doc.StatusSignature = crypto.ComputeStatusSignature(doc);

        var validRevoked = crypto.VerifyDocumentIntegrity(doc, org);
        Assert.True(validRevoked.IsValid);

        // 4. SQL Un-Revocation attack: attacker flips Status back to Issued in SQL without server HMAC key!
        doc.Status = DocumentStatus.Issued;
        doc.RevokedAtUtc = null;
        doc.RevocationReason = null;

        var statusTamper = crypto.VerifyDocumentIntegrity(doc, org);
        Assert.False(statusTamper.IsValid);
        Assert.True(statusTamper.ContentHashMatches);
        Assert.True(statusTamper.Ed25519SignatureValid);
        Assert.False(statusTamper.StatusSignatureValid);
    }

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTime UtcNow => new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        public DateTime UtcNowMicrosecondPrecision => UtcNow;
    }
}
