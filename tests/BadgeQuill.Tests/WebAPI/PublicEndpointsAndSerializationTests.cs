using System.Text.Json;
using System.Text.Json.Serialization;
using BadgeQuill.Application.Features.PublicVerification.Dtos;
using BadgeQuill.Application.Features.PublicVerification.Queries;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Enums;
using BadgeQuill.WebAPI.Controllers;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.WebAPI;

public sealed class PublicEndpointsAndSerializationTests
{
    private static readonly IOptions<BrandOptions> BrandOpts = Options.Create(new BrandOptions
    {
        BrandName = BrandDefaults.BrandName,
        CodePrefix = BrandDefaults.CodePrefix,
        VerifyBaseUrl = "https://verify.badgequill.test/verify",
        DnsTxtPrefix = BrandDefaults.DnsTxtPrefix,
        StudioName = BrandDefaults.StudioName
    });

    [Fact]
    public async Task OpenGraphPreview_RendersEncodedMetaTags_AndDisablesVerificationLogging()
    {
        var sender = new FakeVerifySender(new PublicVerificationResponse(
            DocumentCode: "BQ-2026-OG123456",
            VerificationStatus: nameof(VerificationResultStatus.Valid),
            IsIntegrityValid: true,
            IntegrityFailureReason: null,
            Document: new PublicDocumentDetailsDto(
                Title: "Security <script>alert(1)</script> Certificate",
                Category: nameof(DocumentCategory.Certificate),
                RecipientName: "Deniz \"O'Connor\" <img src=x>",
                IssuedAtUtc: new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc),
                ExpiresAtUtc: null,
                LifecycleStatus: nameof(DocumentStatus.Issued),
                RevokedAtUtc: null,
                RevocationReason: null,
                Metadata: JsonDocument.Parse("{}").RootElement,
                VerifyUrl: "https://verify.badgequill.test/verify/BQ-2026-OG123456",
                ProofJsonUrl: "https://api.badgequill.test/api/public/verify/BQ-2026-OG123456/proof.json"),
            Issuer: new PublicIssuerDto(
                Name: "Kalibre Akademi",
                Slug: "kalibre-akademi",
                LegalEntityName: "Kalibre Akademi A.S.",
                WebsiteDomain: "kalibreakademi.com",
                LogoPath: null,
                PrimaryColor: "#0F172A",
                TrustTier: nameof(TrustTier.OfficiallyVerified),
                DnsVerified: true,
                DomainEmailVerified: true,
                OfficiallyVerifiedAtUtc: new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                JwksUrl: "https://api.badgequill.test/api/public/organizations/kalibre-akademi/.well-known/jwks.json"),
            CryptographicProof: null,
            RenewalChain: null,
            HumanVerificationCount: 7,
            VerifiedAtUtc: new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc)));

        var controller = CreateController(sender);

        var actionResult = await controller.GetOpenGraphPreviewAsync("BQ-2026-OG123456", CancellationToken.None);

        var content = Assert.IsType<ContentResult>(actionResult);
        Assert.Equal("text/html; charset=utf-8", content.ContentType);
        Assert.NotNull(sender.LastQuery);
        Assert.False(sender.LastQuery!.RecordLog);

        var html = content.Content!;
        Assert.Contains("property=\"og:title\"", html);
        Assert.Contains("property=\"og:image\" content=\"https://api.badgequill.test/api/public/verify/BQ-2026-OG123456/png\"", html);
        Assert.Contains("name=\"twitter:card\" content=\"summary_large_image\"", html);
        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
    }

    [Fact]
    public void EmbeddableBadgeScript_EscapesCode_AndSetsSecurityHeaders()
    {
        var controller = CreateController(new FakeVerifySender(null));

        var actionResult = controller.GetEmbeddableBadgeScript("bq-2026-k9x4p2m7\"<script>");

        var content = Assert.IsType<ContentResult>(actionResult);
        Assert.Equal("application/javascript; charset=utf-8", content.ContentType);
        Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());

        var js = content.Content!;
        Assert.DoesNotContain("<script>", js, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://api.badgequill.test/api/public/badge/BQ-2026-K9X4P2M7", js);
        Assert.Contains("document.currentScript", js);
    }

    [Fact]
    public void JsonStringEnumConverter_AcceptsBothStringAndIntegerEnumPayloads()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: true));

        var fromStrings = JsonSerializer.Deserialize<CreateTemplateRequest>(
            """
            {
              "name": "Safety Certificate",
              "category": "HrDocument",
              "orientation": "Portrait",
              "baseStyle": "HrLetterhead",
              "defaultValidityDays": 365
            }
            """,
            options);

        Assert.NotNull(fromStrings);
        Assert.Equal(DocumentCategory.HrDocument, fromStrings!.Category);
        Assert.Equal(TemplateOrientation.Portrait, fromStrings.Orientation);
        Assert.Equal(TemplateBaseStyle.HrLetterhead, fromStrings.BaseStyle);

        var fromInts = JsonSerializer.Deserialize<CreateTemplateRequest>(
            """
            {
              "name": "Dealer Auth",
              "category": 2,
              "orientation": 0,
              "baseStyle": 2
            }
            """,
            options);

        Assert.NotNull(fromInts);
        Assert.Equal(DocumentCategory.Authorization, fromInts!.Category);
        Assert.Equal(TemplateOrientation.Landscape, fromInts.Orientation);
        Assert.Equal(TemplateBaseStyle.CorporateAuth, fromInts.BaseStyle);
    }

    private static PublicVerificationController CreateController(ISender sender)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("api.badgequill.test");

        return new PublicVerificationController(sender, BrandOpts)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    private sealed class FakeVerifySender(PublicVerificationResponse? response) : ISender
    {
        public VerifyDocumentQuery? LastQuery { get; private set; }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is VerifyDocumentQuery query && response is not null)
            {
                LastQuery = query;
                return Task.FromResult((TResponse)(object)response);
            }

            throw new NotSupportedException($"Unexpected request type: {request.GetType().Name}");
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest =>
            throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(
            object request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
