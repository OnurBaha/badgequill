namespace BadgeQuill.Core.Abstractions;

public interface ITenantContext
{
    Guid? OrganizationId { get; }
    Guid? UserId { get; }
    bool IsPlatformAdmin { get; }
    bool IsAuthenticated { get; }
}
