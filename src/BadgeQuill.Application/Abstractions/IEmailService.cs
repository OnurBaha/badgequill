namespace BadgeQuill.Application.Abstractions;

public interface IEmailService
{
    Task SendCorporateOtpEmailAsync(
        string toEmail,
        string organizationName,
        string otpCode,
        int expiresInMinutes,
        CancellationToken cancellationToken = default);
}
