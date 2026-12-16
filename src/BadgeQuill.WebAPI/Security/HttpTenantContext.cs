using System.Security.Claims;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.WebAPI.Security;

/// <summary>
/// Request-scoped ITenantContext backed exclusively by validated JWT claims.
/// Never reads OrganizationId from query strings, headers, or request payloads.
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? UserId => ParseGuidClaim(CustomClaimTypes.UserId);

    public Guid? OrganizationId => ParseGuidClaim(CustomClaimTypes.OrganizationId);

    public string? Role => Principal?.FindFirst(CustomClaimTypes.Role)?.Value;

    public bool IsPlatformAdmin =>
        IsAuthenticated &&
        string.Equals(Role, UserRole.PlatformAdmin.ToString(), StringComparison.OrdinalIgnoreCase);

    private Guid? ParseGuidClaim(string claimType)
    {
        var raw = Principal?.FindFirst(claimType)?.Value;
        return Guid.TryParse(raw, out var parsed) ? parsed : null;
    }
}
