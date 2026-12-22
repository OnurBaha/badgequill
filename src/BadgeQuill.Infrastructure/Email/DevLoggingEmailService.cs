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

    public Task SendExpiryReminderEmailAsync(
        string toEmail,
        string recipientName,
        string organizationName,
        string documentTitle,
        string documentCode,
        DateTime expiresAtUtc,
        int daysRemaining,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[{Brand}] Expiry reminder dispatched to {Email} ({RecipientName}): '{Title}' ({Code}) issued by {Org} expires on {ExpiresAtUtc:yyyy-MM-dd} ({DaysRemaining}d remaining)",
            _brandOptions.BrandName,
            toEmail,
            recipientName,
            documentTitle,
            documentCode,
            organizationName,
            expiresAtUtc,
            daysRemaining);

        return Task.CompletedTask;
    }

    public Task SendWalletOtpEmailAsync(
        string toEmail,
        string otpCode,
        int expiresInMinutes,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[{Brand}] Recipient wallet sign-in OTP dispatched to {Email}: {OtpCode} (expires in {ExpiresInMinutes}m)",
            _brandOptions.BrandName,
            toEmail,
            otpCode,
            expiresInMinutes);

        return Task.CompletedTask;
    }
}
