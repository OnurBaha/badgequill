using System.Net;
using System.Text;
using System.Text.Json;
using BadgeQuill.Application.Features.Directory;
using BadgeQuill.Application.Features.Documents.Queries;
using BadgeQuill.Application.Features.FraudReports;
using BadgeQuill.Application.Features.PublicVerification.Dtos;
using BadgeQuill.Application.Features.PublicVerification.Queries;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Enums;
using BadgeQuill.WebAPI.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/public")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicVerify)]
public sealed class PublicVerificationController(
    ISender sender,
    IOptions<BrandOptions> brandOptions) : ControllerBase
{
    [HttpGet("verify/{code}")]
    [ProducesResponseType<PublicVerificationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<PublicVerificationResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicVerificationResponse>> VerifyAsync(
        string code,
        [FromQuery] VerificationSource source = VerificationSource.DirectLink,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(
            new VerifyDocumentQuery(
                code,
                GetBaseApiUrl(),
                source,
                GetClientIp(),
                Request.Headers.UserAgent.ToString()),
            cancellationToken);

        if (result.VerificationStatus == nameof(VerificationResultStatus.NotFound))
        {
            return NotFound(result);
        }

        return Ok(result);
    }

    [HttpGet("verify/{code}/proof.json")]
    public async Task<IActionResult> DownloadVerifiableCredentialProofAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var json = await sender.Send(
            new GetVerifiableCredentialProofQuery(code, GetBaseApiUrl()),
            cancellationToken);

        var safeCode = code.Trim().ToUpperInvariant();
        Response.Headers.ContentDisposition = $"attachment; filename=\"{safeCode}.vc.json\"";
        return Content(json, "application/ld+json", Encoding.UTF8);
    }

    [HttpGet("verify/{code}/pdf")]
    public async Task<IActionResult> DownloadPublicPdfAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var file = await sender.Send(new RenderPublicDocumentBinaryQuery(code, AsPng: false), cancellationToken);
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpGet("verify/{code}/png")]
    public async Task<IActionResult> DownloadPublicPngAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var file = await sender.Send(new RenderPublicDocumentBinaryQuery(code, AsPng: true), cancellationToken);
        return File(file.Bytes, file.ContentType, file.FileName);
    }

    [HttpGet("organizations/{slug}/.well-known/jwks.json")]
    [ProducesResponseType<JwksResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<JwksResponse>> GetOrganizationJwksAsync(
        string slug,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetOrganizationJwksQuery(slug), cancellationToken);
        Response.Headers.CacheControl = "public, max-age=300";
        return Ok(result);
    }

    [HttpGet("badge/{code}.svg")]
    public async Task<IActionResult> GetLiveSvgBadgeAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var badge = await sender.Send(
            new GetLiveBadgeQuery(
                code,
                GetBaseApiUrl(),
                GetClientIp(),
                Request.Headers.UserAgent.ToString()),
            cancellationToken);

        Response.Headers.CacheControl = "no-cache, max-age=60";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Content(badge.SvgMarkup, "image/svg+xml", Encoding.UTF8);
    }

    [HttpGet("badge/{code}.js")]
    public IActionResult GetEmbeddableBadgeScript(string code)
    {
        var normalizedCode = Uri.EscapeDataString(code.Trim().ToUpperInvariant());
        var verifyUrl = $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{normalizedCode}";
        var svgUrl = $"{GetBaseApiUrl()}/api/public/badge/{normalizedCode}.svg";
        var altText = $"{brandOptions.Value.BrandName} Live Verification Badge";

        var js = $$"""
            (function () {
              var s = document.currentScript;
              if (!s || !s.parentNode) return;
              var a = document.createElement("a");
              a.href = {{JsonSerializer.Serialize(verifyUrl)}};
              a.target = "_blank";
              a.rel = "noopener noreferrer";
              a.style.display = "inline-block";
              a.style.textDecoration = "none";
              var img = document.createElement("img");
              img.src = {{JsonSerializer.Serialize(svgUrl)}};
              img.alt = {{JsonSerializer.Serialize(altText)}};
              img.width = 320;
              img.height = 76;
              img.loading = "lazy";
              img.style.border = "0";
              a.appendChild(img);
              s.parentNode.insertBefore(a, s);
            })();
            """;

        Response.Headers.CacheControl = "public, max-age=300";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Content(js, "application/javascript", Encoding.UTF8);
    }

    [HttpGet("og/verify/{code}")]
    public async Task<IActionResult> GetOpenGraphPreviewAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new VerifyDocumentQuery(
                code,
                GetBaseApiUrl(),
                VerificationSource.DirectLink,
                GetClientIp(),
                Request.Headers.UserAgent.ToString(),
                RecordLog: false),
            cancellationToken);

        var brand = brandOptions.Value.BrandName;
        var verifyUrl = result.Document?.VerifyUrl
            ?? $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{result.DocumentCode}";

        var title = result.Document is not null
            ? $"{result.Document.Title} — {result.Issuer?.Name ?? brand}"
            : $"{brand} Credential Verification";

        var description = result.Document is not null
            ? $"Status: {result.VerificationStatus} | Recipient: {result.Document.RecipientName} | Code: {result.DocumentCode}"
            : $"Verify credential authenticity live with {brand}.";

        var ogImageUrl = result.Document is not null
            ? $"{GetBaseApiUrl()}/api/public/verify/{Uri.EscapeDataString(result.DocumentCode)}/png"
            : null;

        var ogImageMeta = ogImageUrl is not null
            ? $"\n  <meta property=\"og:image\" content=\"{WebUtility.HtmlEncode(ogImageUrl)}\" />\n  <meta name=\"twitter:image\" content=\"{WebUtility.HtmlEncode(ogImageUrl)}\" />"
            : string.Empty;

        var html = $"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <title>{WebUtility.HtmlEncode(title)}</title>
              <meta property="og:type" content="website" />
              <meta property="og:title" content="{WebUtility.HtmlEncode(title)}" />
              <meta property="og:description" content="{WebUtility.HtmlEncode(description)}" />
              <meta property="og:url" content="{WebUtility.HtmlEncode(verifyUrl)}" />
              <meta property="og:site_name" content="{WebUtility.HtmlEncode(brand)}" />{ogImageMeta}
              <meta name="twitter:card" content="summary_large_image" />
              <meta name="twitter:title" content="{WebUtility.HtmlEncode(title)}" />
              <meta name="twitter:description" content="{WebUtility.HtmlEncode(description)}" />
              <meta http-equiv="refresh" content="0;url={WebUtility.HtmlEncode(verifyUrl)}" />
            </head>
            <body>
              <p>Redirecting to <a href="{WebUtility.HtmlEncode(verifyUrl)}">{WebUtility.HtmlEncode(verifyUrl)}</a>...</p>
            </body>
            </html>
            """;

        return Content(html, "text/html", Encoding.UTF8);
    }

    [HttpPost("verify/bulk")]
    [ProducesResponseType<BulkVerificationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BulkVerificationResponse>> BulkVerifyAsync(
        [FromBody] BulkVerifyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new BulkVerifyDocumentsQuery(request.Codes ?? []), cancellationToken);
        return Ok(result);
    }

    [HttpGet("directory/{orgSlug}")]
    [ProducesResponseType<PublicDirectoryResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicDirectoryResponse>> GetPublicDirectoryAsync(
        string orgSlug,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(
            new GetPublicOrganizationDirectoryQuery(orgSlug, search, page, pageSize),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("fraud-reports")]
    [EnableRateLimiting(RateLimitPolicies.AuthStrict)]
    [ProducesResponseType<FraudReportDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<FraudReportDto>> SubmitFraudReportAsync(
        [FromBody] SubmitFraudReportRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new SubmitFraudReportCommand(
                request.AttemptedCode,
                request.ReasonCategory,
                request.Details,
                request.ReporterEmail,
                GetClientIp()),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    private string GetBaseApiUrl() => $"{Request.Scheme}://{Request.Host}";
    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record BulkVerifyRequest(string[]? Codes);

public sealed record SubmitFraudReportRequest(
    string AttemptedCode,
    string ReasonCategory,
    string Details,
    string? ReporterEmail);
