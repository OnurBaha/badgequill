using System.Net;
using System.Net.Sockets;

namespace BadgeQuill.Core.Security;

public sealed record UrlValidationResult(bool IsValid, string? ErrorMessage, Uri? NormalizedUri);

/// <summary>
/// Pure IP/URI Server-Side Request Forgery (SSRF) validator blocking loopback, RFC 1918 private networks,
/// CGNAT, link-local / cloud metadata endpoints (169.254.0.0/16), multicast, and IPv6 ULA ranges.
/// </summary>
public static class SsrfUrlGuard
{
    private static readonly string[] BlockedHostSuffixes =
    [
        ".local",
        ".localhost",
        ".internal",
        ".home.arpa"
    ];

    public static UrlValidationResult ValidateStaticUri(string? rawUrl, bool allowInsecureHttp = false)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return new UrlValidationResult(false, "Webhook URL is required.", null);
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return new UrlValidationResult(false, "Webhook URL must be a valid absolute URI.", null);
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            !(allowInsecureHttp && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            return new UrlValidationResult(false, "Webhook URL must use HTTPS.", null);
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return new UrlValidationResult(false, "Webhook URL must not embed credentials.", null);
        }

        var host = uri.DnsSafeHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host) ||
            host == "localhost" ||
            host == "metadata.google.internal" ||
            host == "metadata.goog" ||
            BlockedHostSuffixes.Any(s => host.EndsWith(s, StringComparison.Ordinal)))
        {
            return new UrlValidationResult(false, "Webhook host points to a blocked local or internal hostname.", null);
        }

        if (IPAddress.TryParse(host, out var literalIp) && IsRestrictedIpAddress(literalIp))
        {
            return new UrlValidationResult(false, "Webhook URL cannot target private, loopback, or link-local IP addresses.", null);
        }

        return new UrlValidationResult(true, null, uri);
    }

    public static bool IsRestrictedIpAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) ||
            address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.Broadcast) ||
            address.Equals(IPAddress.None))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            var b0 = bytes[0];
            var b1 = bytes[1];

            // 0.0.0.0/8 (Current network)
            if (b0 == 0) return true;
            // 10.0.0.0/8 (RFC 1918 private)
            if (b0 == 10) return true;
            // 100.64.0.0/10 (Carrier-grade NAT RFC 6598)
            if (b0 == 100 && b1 is >= 64 and <= 127) return true;
            // 127.0.0.0/8 (Loopback)
            if (b0 == 127) return true;
            // 169.254.0.0/16 (Link-local & AWS/GCP/Azure metadata IMDS)
            if (b0 == 169 && b1 == 254) return true;
            // 172.16.0.0/12 (RFC 1918 private)
            if (b0 == 172 && b1 is >= 16 and <= 31) return true;
            // 192.0.0.0/24 (IETF protocol assignments) & 192.0.2.0/24 (TEST-NET-1)
            if (b0 == 192 && b1 == 0 && bytes[2] is 0 or 2) return true;
            // 192.168.0.0/16 (RFC 1918 private)
            if (b0 == 192 && b1 == 168) return true;
            // 198.18.0.0/15 (Benchmarking)
            if (b0 == 198 && b1 is 18 or 19) return true;
            // 224.0.0.0/4 (Multicast) & 240.0.0.0/4 (Reserved/Broadcast)
            if (b0 >= 224) return true;

            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || address.IsIPv6Teredo)
            {
                return true;
            }

            // fc00::/7 (Unique Local Address - private IPv6)
            if ((bytes[0] & 0xFE) == 0xFC)
            {
                return true;
            }

            // ff00::/8 (Multicast)
            if (bytes[0] == 0xFF)
            {
                return true;
            }

            return false;
        }

        return true;
    }
}
