using System.Net;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Security;

public sealed class HmacIpHashService : IIpHashService
{
    private readonly SecurityOptions _options;

    public HmacIpHashService(IOptions<SecurityOptions> options)
    {
        _options = options.Value;
    }

    public string? HashIpAddress(string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(ipAddress))
        {
            return null;
        }

        var normalized = ipAddress.Trim();
        if (IPAddress.TryParse(normalized, out var parsed))
        {
            if (parsed.IsIPv4MappedToIPv6)
            {
                parsed = parsed.MapToIPv4();
            }

            normalized = parsed.ToString();
        }

        return ComputeKeyedHash(normalized, "client-ip");
    }

    public string ComputeKeyedHash(string input, string domainPurpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(domainPurpose);

        if (string.IsNullOrWhiteSpace(_options.IpLogPepper) || _options.IpLogPepper.Length < 16)
        {
            throw new InvalidOperationException("Security:IpLogPepper must be configured and at least 16 characters.");
        }

        return CryptoTokenHelper.ComputeHmacSha256Hex($"{domainPurpose}:{input}", _options.IpLogPepper);
    }

    public bool VerifyKeyedHash(string input, string domainPurpose, string expectedHexHash)
    {
        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(expectedHexHash))
        {
            return false;
        }

        var computed = ComputeKeyedHash(input, domainPurpose);
        return CryptoTokenHelper.FixedTimeEqualsHex(computed, expectedHexHash);
    }
}
