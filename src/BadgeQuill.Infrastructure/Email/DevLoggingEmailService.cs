using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Email;

/// <summary>
/// Development email transport that logs verification codes cleanly to the structured logger.
/// Replaced with an SMTP/transactional provider in production deployments.
/// </summary>
public sealed class DevLoggingEmailService : IEmailService
{
    private readonly ILogger<DevLoggingEmailService> _logger;
    private readonly BrandOptions _brandOptions;

    public DevLoggingEmailService(ILogger<DevLoggingEmailService> logger, IOptions<BrandOptions> brandOptions)
    {
        _logger = logger;
        _brandOptions = brandOptions.Value;
    }

    public Task SendCorporateOtpEmailAsync(
        string toEmail,
        string organizationName,
        string otpCode,
        int expiresInMinutes,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[{Brand}] Corporate email verification OTP dispatched to {Email} for organization {Organization}: {OtpCode} (expires in {ExpiresInMinutes}m)",
            _brandOptions.BrandName,
            toEmail,
            organizationName,
            otpCode,
            expiresInMinutes);

        return Task.CompletedTask;
    }
}
