using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Application.Common.Security;

/// <summary>
/// Declarative RBAC and tenant-context gate evaluated automatically by AuthorizationBehavior.
/// </summary>
public interface IAuthorizedRequest
{
    IReadOnlyCollection<UserRole> AllowedRoles { get; }
    bool RequireOrganizationContext => false;
}
