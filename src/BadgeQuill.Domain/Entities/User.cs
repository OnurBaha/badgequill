using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

public sealed class User : SoftDeletableEntity
{
    public Guid? OrganizationId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;

    public byte[] PasswordHash { get; set; } = [];
    public byte[] PasswordSalt { get; set; } = [];
    public int PasswordIterations { get; set; }

    public UserRole Role { get; set; } = UserRole.Issuer;
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAtUtc { get; set; }

    public Organization? Organization { get; set; }
}
