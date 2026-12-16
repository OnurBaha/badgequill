namespace BadgeQuill.Core.Abstractions;

public interface ITenantContext
{
    Guid? OrganizationId { get; }
    Guid? UserId { get; }
    string? Role { get; }
    bool IsPlatformAdmin { get; }
    bool IsAuthenticated { get; }
}
