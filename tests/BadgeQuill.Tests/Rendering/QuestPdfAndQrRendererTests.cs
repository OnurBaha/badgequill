using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Rendering;

namespace BadgeQuill.Tests.Rendering;

public sealed class QuestPdfAndQrRendererTests
{
    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // Minimal valid 1x1 white PNG for custom background / logo tests
    private static readonly byte[] Sample1x1Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=");

    private static DocumentRenderModel BuildSampleModel(
        TemplateBaseStyle style,
        TemplateOrientation orientation,
        byte[]? backgroundBytes = null,
        string layoutJson = "{}",
        string? watermark = null) => new(
        BrandName: BrandDefaults.BrandName,
        OrganizationName: "Kalibre Akademi & İSG Merkezi",
        OrganizationLegalName: "Kalibre Eğitim A.Ş.",
        VerifiedDomain: "kalibreakademi.com",
        OrganizationPrimaryColor: "#0F172A",
        OrganizationTrustTier: TrustTier.OfficiallyVerified,
        OrganizationLogoBytes: Sample1x1Png,
        Orientation: orientation,
        BaseStyle: style,
        BackgroundImageBytes: backgroundBytes,
        LayoutConfigJson: layoutJson,
        DocumentCode: "BQ-2026-K9X4P2M7",
        Category: DocumentCategory.Certificate,
        Title: "İleri Seviye .NET 10 ve PostgreSQL Mimarisi",
        RecipientName: "Ahmet Emre Çelik",
        IssuedAtUtc: new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc),
        ExpiresAtUtc: new DateTime(2027, 12, 16, 10, 0, 0, DateTimeKind.Utc),
        MetadataJson: """{"courseHours":"48","grade":"Üstün Başarı","programCode":"NET10-PG16"}""",
        VerifyUrl: "https://verify.badgequill.com/BQ-2026-K9X4P2M7",
        PayloadSha256: "a1b2c3d4e5f67890a1b2c3d4e5f67890a1b2c3d4e5f67890a1b2c3d4e5f67890",
        PrimarySigner: new SignerRenderSnapshot("Dr. Kerem Aydın", "Eğitim Direktörü", Sample1x1Png),
        SecondarySigner: new SignerRenderSnapshot("Selin Kaya", "Genel Müdür", null),
        WatermarkText: watermark);

    [Theory]
    [InlineData(TemplateBaseStyle.ClassicAcademic, TemplateOrientation.Landscape)]
    [InlineData(TemplateBaseStyle.ModernMinimal, TemplateOrientation.Landscape)]
    [InlineData(TemplateBaseStyle.CorporateAuth, TemplateOrientation.Landscape)]
    [InlineData(TemplateBaseStyle.HrLetterhead, TemplateOrientation.Portrait)]
    public void RenderPdf_GeneratesValidPdf_ForAll4BuiltInStyles(
        TemplateBaseStyle style,
        TemplateOrientation orientation)
    {
        var renderer = new QuestPdfDocumentRenderer();
        var pdfBytes = renderer.RenderPdf(BuildSampleModel(style, orientation));

        Assert.True(pdfBytes.Length > 2000);
        Assert.True(pdfBytes.AsSpan().StartsWith(PdfMagic), "Output must start with %PDF- magic bytes.");
    }

    [Fact]
    public void RenderPdf_AndRenderPng_SupportCustomUploadOverlayAndWatermark()
    {
        var renderer = new QuestPdfDocumentRenderer();
        var customLayout = """
            {
              "fields": [
                { "token": "{{RecipientName}}", "x": 15, "y": 42, "width": 70, "fontSize": 26, "fontWeight": "bold", "color": "#0F172A", "textAlign": "center" },
                { "token": "{{Title}}", "x": 15, "y": 30, "width": 70, "fontSize": 16, "fontWeight": "semibold", "color": "#1D4ED8", "textAlign": "center" },
                { "token": "{{courseHours}} Saat", "x": 15, "y": 58, "width": 30, "fontSize": 12, "color": "#334155", "textAlign": "left" },
                { "token": "{{QrCode}}", "x": 82, "y": 72, "width": 11 }
              ]
            }
            """;

        var model = BuildSampleModel(
            TemplateBaseStyle.CustomUpload,
            TemplateOrientation.Landscape,
            backgroundBytes: Sample1x1Png,
            layoutJson: customLayout,
            watermark: "REVOKED");

        var pdfBytes = renderer.RenderPdf(model);
        Assert.True(pdfBytes.Length > 2000);
        Assert.True(pdfBytes.AsSpan().StartsWith(PdfMagic));

        var pngBytes = renderer.RenderPng(model);
        Assert.True(pngBytes.Length > 2000);
        Assert.True(pngBytes.AsSpan().StartsWith(PngMagic), "PNG output must start with PNG magic bytes.");
    }
}
