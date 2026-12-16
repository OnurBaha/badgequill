using BadgeQuill.Core.Abstractions;

namespace BadgeQuill.Infrastructure.Tenancy;

/// <summary>
/// Default fail-closed tenant context used when no HTTP user/API-key context is active.
/// Replaced by JWT or API-key tenant context on authenticated HTTP requests.
/// </summary>
public sealed class AnonymousTenantContext : ITenantContext
{
    public Guid? OrganizationId => null;
    public Guid? UserId => null;
    public string? Role => null;
    public bool IsPlatformAdmin => false;
    public bool IsAuthenticated => false;
}
