using System.Net;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Webhooks;

/// <summary>
/// Combines static URI inspection with live DNS resolution to prevent SSRF and DNS rebinding attacks.
/// </summary>
public sealed class SsrfSafeWebhookUrlValidator(IOptions<WebhookOptions> options) : IWebhookUrlValidator
{
    public async Task<WebhookUrlCheckResult> ValidateAsync(string url, CancellationToken cancellationToken = default)
    {
        var staticCheck = SsrfUrlGuard.ValidateStaticUri(url, options.Value.AllowInsecureHttp);
        if (!staticCheck.IsValid || staticCheck.NormalizedUri is null)
        {
            return new WebhookUrlCheckResult(false, staticCheck.ErrorMessage);
        }

        var host = staticCheck.NormalizedUri.DnsSafeHost;

        if (IPAddress.TryParse(host, out var literalIp))
        {
            return SsrfUrlGuard.IsRestrictedIpAddress(literalIp)
                ? new WebhookUrlCheckResult(false, "Webhook URL cannot target private, loopback, or link-local IP addresses.")
                : new WebhookUrlCheckResult(true, null);
        }

        try
        {
            var resolvedAddresses = await System.Net.Dns.GetHostAddressesAsync(host, cancellationToken);
            if (resolvedAddresses.Length == 0)
            {
                return new WebhookUrlCheckResult(false, "Webhook hostname could not be resolved.");
            }

            foreach (var ip in resolvedAddresses)
            {
                if (SsrfUrlGuard.IsRestrictedIpAddress(ip))
                {
                    return new WebhookUrlCheckResult(
                        false,
                        "Webhook hostname resolves to a restricted internal or private IP address.");
                }
            }

            return new WebhookUrlCheckResult(true, null);
        }
        catch (Exception ex)
        {
            return new WebhookUrlCheckResult(false, $"Webhook hostname DNS resolution failed: {ex.Message}");
        }
    }
}
