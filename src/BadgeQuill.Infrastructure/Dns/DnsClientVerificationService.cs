using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Text;
using DnsClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Dns;

/// <summary>
/// Performs real async DNS TXT record resolution to confirm organization domain ownership (Tier 1).
/// Checks both the apex domain and `_{dnsTxtPrefix}.{domain}` subdomain.
/// </summary>
public sealed class DnsClientVerificationService(
    IOptions<BrandOptions> brandOptions,
    ILogger<DnsClientVerificationService> logger) : IDnsVerificationService
{
    public async Task<DnsTxtCheckResult> VerifyTxtRecordAsync(
        string domain,
        string expectedToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(expectedToken))
        {
            return new DnsTxtCheckResult(false, [], "Domain and expected verification token are required.");
        }

        var normalizedDomain = TextNormalizer.NormalizeDomain(domain);
        var subdomainHost = $"_{brandOptions.Value.DnsTxtPrefix}.{normalizedDomain}";
        var observed = new List<string>();

        try
        {
            var lookupOptions = new LookupClientOptions
            {
                UseCache = false,
                Timeout = TimeSpan.FromSeconds(5),
                Retries = 1
            };

            var client = new LookupClient(lookupOptions);

            foreach (var host in new[] { normalizedDomain, subdomainHost })
            {
                var response = await client.QueryAsync(host, QueryType.TXT, QueryClass.IN, cancellationToken);
                foreach (var record in response.Answers.TxtRecords())
                {
                    var joined = string.Concat(record.Text).Trim();
                    if (!string.IsNullOrWhiteSpace(joined))
                    {
                        observed.Add(joined);
                    }
                }
            }

            var isVerified = observed.Any(txt =>
                string.Equals(txt, expectedToken.Trim(), StringComparison.Ordinal));

            return new DnsTxtCheckResult(isVerified, observed, null);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "DNS TXT verification lookup failed for domain {Domain}", normalizedDomain);
            return new DnsTxtCheckResult(false, observed, $"DNS lookup failed: {ex.Message}");
        }
    }
}
