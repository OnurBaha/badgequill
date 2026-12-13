using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

public sealed class OrganizationSigner : SoftDeletableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? SignatureImagePath { get; set; }
    public bool IsDefault { get; set; }

    public Organization Organization { get; set; } = null!;
}
