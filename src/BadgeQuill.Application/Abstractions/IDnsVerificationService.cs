namespace BadgeQuill.Application.Abstractions;

public sealed record DnsTxtCheckResult(
    bool IsVerified,
    IReadOnlyList<string> ObservedTxtRecords,
    string? ErrorMessage);

public interface IDnsVerificationService
{
    Task<DnsTxtCheckResult> VerifyTxtRecordAsync(
        string domain,
        string expectedToken,
        CancellationToken cancellationToken = default);
}
