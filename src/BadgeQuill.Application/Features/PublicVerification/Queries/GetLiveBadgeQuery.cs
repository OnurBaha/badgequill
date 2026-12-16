using System.Security;
using BadgeQuill.Application.Features.PublicVerification.Dtos;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.PublicVerification.Queries;

public sealed record GetLiveBadgeQuery(
    string DocumentCode,
    string BaseApiUrl,
    string? ClientIp = null,
    string? UserAgent = null) : IRequest<LiveBadgeResult>;

public sealed class GetLiveBadgeQueryHandler(
    ISender sender,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetLiveBadgeQuery, LiveBadgeResult>
{
    public async Task<LiveBadgeResult> Handle(
        GetLiveBadgeQuery request,
        CancellationToken cancellationToken)
    {
        var verification = await sender.Send(
            new VerifyDocumentQuery(
                request.DocumentCode,
                request.BaseApiUrl,
                VerificationSource.EmbedBadge,
                request.ClientIp,
                request.UserAgent,
                RecordLog: true),
            cancellationToken);

        var verifyUrl = verification.Document?.VerifyUrl
            ?? $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{verification.DocumentCode}";

        var issuerName = verification.Issuer?.Name ?? brandOptions.Value.BrandName;
        var title = verification.Document?.Title ?? "Credential Verification";

        var svg = SvgBadgeRenderer.Render(
            brandName: brandOptions.Value.BrandName,
            issuerName: issuerName,
            status: verification.VerificationStatus,
            documentCode: verification.DocumentCode);

        return new LiveBadgeResult(
            verification.DocumentCode,
            verification.VerificationStatus,
            issuerName,
            title,
            verifyUrl,
            svg);
    }
}

public static class SvgBadgeRenderer
{
    public static string Render(string brandName, string issuerName, string status, string documentCode)
    {
        var (statusLabel, accentColor, bgColor) = status switch
        {
            nameof(VerificationResultStatus.Valid) => ("VERIFIED", "#059669", "#ECFDF5"),
            nameof(VerificationResultStatus.Expired) => ("EXPIRED", "#D97706", "#FFFBEB"),
            nameof(VerificationResultStatus.Revoked) => ("REVOKED", "#E11D48", "#FFF1F2"),
            nameof(VerificationResultStatus.Tampered) => ("TAMPERED", "#B91C1C", "#FEF2F2"),
            _ => ("NOT FOUND", "#475569", "#F8FAFC")
        };

        var safeIssuer = TruncateAndEscape(issuerName, 34);
        var safeBrand = TruncateAndEscape(brandName, 18);
        var safeCode = TruncateAndEscape(documentCode, 28);
        var safeStatus = SecurityElement.Escape(statusLabel) ?? statusLabel;

        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="320" height="76" viewBox="0 0 320 76" role="img" aria-label="{safeBrand} {safeStatus}: {safeCode}">
              <rect x="0.5" y="0.5" width="319" height="75" rx="8" fill="#FFFFFF" stroke="#E2E8F0"/>
              <rect x="0.5" y="0.5" width="6" height="75" rx="3" fill="{accentColor}"/>
              <rect x="206" y="14" width="98" height="24" rx="12" fill="{bgColor}" stroke="{accentColor}" stroke-width="0.75"/>
              <text x="255" y="30" text-anchor="middle" font-family="Inter, -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif" font-size="11" font-weight="700" fill="{accentColor}">{safeStatus}</text>
              <text x="18" y="28" font-family="Inter, -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif" font-size="13" font-weight="600" fill="#0F172A">{safeIssuer}</text>
              <text x="18" y="48" font-family="ui-monospace, SFMono-Regular, Menlo, monospace" font-size="11" fill="#475569">{safeCode}</text>
              <text x="18" y="64" font-family="Inter, -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif" font-size="10" fill="#64748B">Verified live by {safeBrand}</text>
            </svg>
            """;
    }

    private static string TruncateAndEscape(string input, int maxLen)
    {
        var trimmed = string.IsNullOrWhiteSpace(input) ? string.Empty : input.Trim();
        var shortened = trimmed.Length > maxLen ? trimmed[..(maxLen - 1)] + "…" : trimmed;
        return SecurityElement.Escape(shortened) ?? string.Empty;
    }
}
