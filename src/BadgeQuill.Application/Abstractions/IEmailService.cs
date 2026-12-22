namespace BadgeQuill.Application.Abstractions;

public interface IEmailService
{
    Task SendCorporateOtpEmailAsync(
        string toEmail,
        string organizationName,
        string otpCode,
        int expiresInMinutes,
        CancellationToken cancellationToken = default);

    Task SendExpiryReminderEmailAsync(
        string toEmail,
        string recipientName,
        string organizationName,
        string documentTitle,
        string documentCode,
        DateTime expiresAtUtc,
        int daysRemaining,
        CancellationToken cancellationToken = default);

    Task SendWalletOtpEmailAsync(
        string toEmail,
        string otpCode,
        int expiresInMinutes,
        CancellationToken cancellationToken = default);
}
