using BadgeQuill.Application.Features.Auth.Dtos;
using BadgeQuill.Domain.Entities;

namespace BadgeQuill.Application.Features.Auth;

internal static class AuthMappings
{
    public static CurrentUserDto ToCurrentUserDto(User user, Organization? organization)
    {
        var orgSummary = organization is null
            ? null
            : new OrganizationSummaryDto(
                organization.Id,
                organization.Name,
                organization.Slug,
                organization.WebsiteDomain,
                organization.TrustTier.ToString(),
                organization.DnsVerifiedAtUtc.HasValue,
                organization.DomainEmailVerifiedAtUtc.HasValue,
                organization.RequireApprovalWorkflow);

        return new CurrentUserDto(
            user.Id,
            user.FullName,
            user.Email,
            user.Role.ToString(),
            user.OrganizationId,
            orgSummary);
    }

    public static string MaskEmail(string email)
    {
        var atIndex = email.IndexOf('@');
        if (atIndex <= 1)
        {
            return "***" + (atIndex >= 0 ? email[atIndex..] : string.Empty);
        }

        var local = email[..atIndex];
        var domain = email[atIndex..];
        var visibleCount = Math.Min(2, local.Length - 1);
        return $"{local[..visibleCount]}***{domain}";
    }
}
