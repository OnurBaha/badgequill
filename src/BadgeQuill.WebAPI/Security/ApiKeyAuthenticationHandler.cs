using System.Security.Claims;
using System.Text.Encodings.Web;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.WebAPI.Security;

public static class ApiKeyAuthenticationDefaults
{
    public const string Scheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
    public const string ScopeClaimType = "scope";
    public const string ApiKeyIdClaimType = "api_key_id";

    public const string PolicyDocumentsRead = "ApiKeyDocumentsRead";
    public const string PolicyDocumentsWrite = "ApiKeyDocumentsWrite";
}

/// <summary>
/// Authenticates external B2B requests presenting an `X-Api-Key` header against SHA-256
/// hashed ApiKeys, populating standard tenant claims (`org_id`, `role`, `scope`) so EF Core 10
/// Named Global Query Filters isolate external API calls automatically.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyAuthenticationDefaults.HeaderName, out var headerValues))
        {
            return AuthenticateResult.NoResult();
        }

        var rawKey = headerValues.ToString().Trim();
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return AuthenticateResult.Fail("API key header is empty.");
        }

        var keyHash = CryptoTokenHelper.ComputeSha256Hex(rawKey);
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        // Disable ONLY Tenant filter while keeping SoftDelete active
        var apiKey = await dbContext.ApiKeys
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(k => k.Organization)
            .FirstOrDefaultAsync(k => k.KeyHash == keyHash, Context.RequestAborted);

        if (apiKey is null || apiKey.IsRevoked)
        {
            return AuthenticateResult.Fail("Invalid or revoked API key.");
        }

        if (apiKey.ExpiresAtUtc.HasValue && apiKey.ExpiresAtUtc.Value <= now)
        {
            return AuthenticateResult.Fail("API key has expired.");
        }

        if (apiKey.Organization is null || apiKey.Organization.DeletedAtUtc.HasValue)
        {
            return AuthenticateResult.Fail("Organization associated with this API key is unavailable.");
        }

        // Throttle LastUsedAtUtc updates to avoid write amplification under high API burst traffic
        if (!apiKey.LastUsedAtUtc.HasValue || (now - apiKey.LastUsedAtUtc.Value) > TimeSpan.FromMinutes(1))
        {
            apiKey.LastUsedAtUtc = now;
            await dbContext.SaveChangesAsync(Context.RequestAborted);
        }

        var claims = new List<Claim>
        {
            new(CustomClaimTypes.OrganizationId, apiKey.OrganizationId.ToString()),
            new(CustomClaimTypes.Role, UserRole.OrgAdmin.ToString()),
            new(ApiKeyAuthenticationDefaults.ApiKeyIdClaimType, apiKey.Id.ToString())
        };

        foreach (var scope in apiKey.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            claims.Add(new Claim(ApiKeyAuthenticationDefaults.ScopeClaimType, scope));
        }

        var identity = new ClaimsIdentity(claims, ApiKeyAuthenticationDefaults.Scheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, ApiKeyAuthenticationDefaults.Scheme);

        return AuthenticateResult.Success(ticket);
    }
}
