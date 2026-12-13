using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

public sealed class Organization : SoftDeletableEntity
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;

    public string? LegalEntityName { get; set; }
    public string? TaxNumber { get; set; }
    public string? MersisNumber { get; set; }

    public string? WebsiteDomain { get; set; }
    public string? LogoPath { get; set; }
    public string PrimaryColor { get; set; } = "#0F172A";

    public TrustTier TrustTier { get; set; } = TrustTier.Unverified;
    public string? DnsVerificationToken { get; set; }
    public DateTime? DnsVerifiedAtUtc { get; set; }
    public DateTime? DomainEmailVerifiedAtUtc { get; set; }
    public DateTime? OfficiallyVerifiedAtUtc { get; set; }

    public bool RequireApprovalWorkflow { get; set; }
    public bool EnablePublicDirectory { get; set; }
    public string RenewalReminderDaysJson { get; set; } = "[30,7,1]";

    public string? ActiveSigningKeyId { get; set; }
    public string? Ed25519PublicKeyPem { get; set; }
    public string? Ed25519PrivateKeyEncrypted { get; set; }

    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<OrganizationSigner> Signers { get; set; } = new List<OrganizationSigner>();
    public ICollection<DocumentTemplate> Templates { get; set; } = new List<DocumentTemplate>();
    public ICollection<KybVerificationRequest> KybRequests { get; set; } = new List<KybVerificationRequest>();
    public ICollection<IssuedDocument> IssuedDocuments { get; set; } = new List<IssuedDocument>();
    public ICollection<ApiKey> ApiKeys { get; set; } = new List<ApiKey>();
    public ICollection<WebhookEndpoint> WebhookEndpoints { get; set; } = new List<WebhookEndpoint>();
}
