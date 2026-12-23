using System.Globalization;
using System.Text;
using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Domain.Enums;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BadgeQuill.Infrastructure.Rendering;

/// <summary>
/// Deterministic PDF and 150 DPI PNG credential renderer backed by QuestPDF (Community)
/// and QRCoder (PngByteQRCode with strict `using` disposal).
/// Supports 10 curated vector-ornamented institutional presets (light &amp; dark finishes,
/// bilingual TR+EN layouts, scalloped Ed25519 seals, guilloché security waves, architectural spines)
/// plus CustomUpload percentage-coordinate overlays from a single IDocument pipeline.
/// </summary>
public sealed class QuestPdfDocumentRenderer : IDocumentRenderer
{
    public static readonly IReadOnlyList<string> SupportedPresetThemes =
    [
        "royal-prestige",
        "swiss-editorial",
        "obsidian-platinum",
        "official-guilloche",
        "executive-letterhead",
        "emerald-accreditation",
        "crimson-honor",
        "arctic-calibration",
        "midnight-cyber",
        "minimal-atelier"
    ];

    static QuestPdfDocumentRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] RenderPdf(DocumentRenderModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var qrBytes = GenerateQrPngBytes(model.VerifyUrl);
        var document = new CredentialPdfDocument(model, qrBytes);
        return document.GeneratePdf();
    }

    public byte[] RenderPng(DocumentRenderModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var qrBytes = GenerateQrPngBytes(model.VerifyUrl);
        var document = new CredentialPdfDocument(model, qrBytes);
        var settings = new ImageGenerationSettings
        {
            ImageFormat = ImageFormat.Png,
            RasterDpi = 150
        };

        var pages = document.GenerateImages(settings);
        return pages.First();
    }

    private static byte[] GenerateQrPngBytes(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrData);
        return qrCode.GetGraphic(8);
    }

    private sealed class CredentialPdfDocument(DocumentRenderModel model, byte[] qrBytes) : IDocument
    {
        public DocumentMetadata GetMetadata() => new()
        {
            Title = $"{model.Title} — {model.RecipientName}",
            Author = model.OrganizationName,
            Creator = model.BrandName,
            Subject = $"{model.Category} Credential ({model.DocumentCode})"
        };

        public void Compose(IDocumentContainer container)
        {
            var isLandscape = model.Orientation == TemplateOrientation.Landscape;
            var pageSize = isLandscape ? PageSizes.A4.Landscape() : PageSizes.A4;
            var layout = ParseLayoutOptions(model.LayoutConfigJson, model.BaseStyle, model.OrganizationPrimaryColor);
            var metadata = ParseMetadataPairs(model.MetadataJson);

            container.Page(page =>
            {
                page.Size(pageSize);

                if (model.BaseStyle == TemplateBaseStyle.CustomUpload && model.BackgroundImageBytes is { Length: > 0 })
                {
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontFamily(Fonts.Arial).FontColor("#0F172A").FontSize(10));
                    page.Margin(0);
                    page.Background().Image(model.BackgroundImageBytes).FitArea();
                    page.Content().Element(c => ComposeCustomOverlay(c, pageSize, layout.AccentColor, metadata));
                }
                else
                {
                    var isDark = layout.PresetTheme is "obsidian-platinum" or "midnight-cyber";
                    var pageBg = layout.PresetTheme switch
                    {
                        "royal-prestige" => "#FDFBF7",
                        "obsidian-platinum" => "#090D16",
                        "emerald-accreditation" => "#F7FAF8",
                        "crimson-honor" => "#FCF9F4",
                        "midnight-cyber" => "#070B14",
                        "minimal-atelier" => "#FAF8F5",
                        _ => "#FFFFFF"
                    };

                    page.PageColor(pageBg);
                    page.DefaultTextStyle(x => x
                        .FontFamily(Fonts.Arial)
                        .FontColor(isDark ? "#F8FAFC" : "#0F172A")
                        .FontSize(10));

                    page.Margin(0);
                    page.Background().Svg(BuildPresetBackgroundSvg(layout.PresetTheme, layout.AccentColor, isLandscape));
                    page.Content().Element(c => ComposePresetContent(c, layout, metadata, isLandscape));
                }

                if (!string.IsNullOrWhiteSpace(model.WatermarkText))
                {
                    var watermarkColor = layout.PresetTheme is "obsidian-platinum" or "midnight-cyber"
                        ? "#38F87171"
                        : "#28B91C1C";
                    page.Foreground().AlignCenter().AlignMiddle().Rotate(-30)
                        .Text(model.WatermarkText.ToUpperInvariant())
                        .FontSize(64)
                        .Bold()
                        .FontColor(watermarkColor);
                }
            });
        }

        private void ComposePresetContent(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            switch (layout.PresetTheme)
            {
                case "royal-prestige":
                    ComposeOrnateDiploma(container, layout, metadata, isLandscape,
                        primaryInk: "#0F1D3A",
                        accent: ResolveOrDefault(layout.AccentColor, "#C6A15B", "#0F172A"),
                        secondaryAccent: "#927234",
                        badgeBg: "#F7F1E3",
                        cardBg: "#FAF6EC",
                        cardBorder: "#E5D5B0",
                        sealPrimary: "#C6A15B",
                        sealCore: "#0F1D3A",
                        bannerText: layout.Bilingual
                            ? "CERTIFICATE OF ACHIEVEMENT  •  BAŞARI SERTİFİKASI"
                            : "CERTIFICATE OF ACHIEVEMENT");
                    break;

                case "emerald-accreditation":
                    ComposeOrnateDiploma(container, layout, metadata, isLandscape,
                        primaryInk: "#064E3B",
                        accent: ResolveOrDefault(layout.AccentColor, "#065F46", "#0F172A"),
                        secondaryAccent: "#B8934A",
                        badgeBg: "#ECFDF5",
                        cardBg: "#F0F7F4",
                        cardBorder: "#B7D9C9",
                        sealPrimary: "#065F46",
                        sealCore: "#B8934A",
                        bannerText: layout.Bilingual
                            ? "OFFICIAL ACCREDITATION  •  RESMİ AKREDİTASYON BELGESİ"
                            : "OFFICIAL ACCREDITATION RECORD");
                    break;

                case "crimson-honor":
                    ComposeOrnateDiploma(container, layout, metadata, isLandscape,
                        primaryInk: "#5C0F20",
                        accent: ResolveOrDefault(layout.AccentColor, "#7F1D1D", "#0F172A"),
                        secondaryAccent: "#C6A15B",
                        badgeBg: "#FDF2F4",
                        cardBg: "#FAF4EF",
                        cardBorder: "#E4C7C9",
                        sealPrimary: "#7F1D1D",
                        sealCore: "#C6A15B",
                        bannerText: layout.Bilingual
                            ? "DIPLOMA OF HONOR  •  ONUR VE BAŞARI DİPLOMASI"
                            : "DIPLOMA OF DISTINCTION & HONOR");
                    break;

                case "swiss-editorial":
                    ComposeSwissEditorial(container, layout, metadata, isLandscape);
                    break;

                case "obsidian-platinum":
                    ComposeDarkLuxury(container, layout, metadata, isLandscape, isCyber: false);
                    break;

                case "midnight-cyber":
                    ComposeDarkLuxury(container, layout, metadata, isLandscape, isCyber: true);
                    break;

                case "official-guilloche":
                    ComposeOfficialGuilloche(container, layout, metadata, isLandscape);
                    break;

                case "executive-letterhead":
                    ComposeExecutiveLetterhead(container, layout, metadata, isLandscape);
                    break;

                case "arctic-calibration":
                    ComposeArcticCalibration(container, layout, metadata, isLandscape);
                    break;

                case "minimal-atelier":
                    ComposeMinimalAtelier(container, layout, metadata, isLandscape);
                    break;

                default:
                    ComposeSwissEditorial(container, layout, metadata, isLandscape);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // 1, 6, 7: ROYAL PRESTIGE / EMERALD ACCREDITATION / CRIMSON HONOR
        // ------------------------------------------------------------------
        private void ComposeOrnateDiploma(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape,
            string primaryInk,
            string accent,
            string secondaryAccent,
            string badgeBg,
            string cardBg,
            string cardBorder,
            string sealPrimary,
            string sealCore,
            string bannerText)
        {
            var padX = isLandscape ? 58f : 44f;
            var padY = isLandscape ? 42f : 52f;

            container.PaddingHorizontal(padX).PaddingVertical(padY).Decoration(dec =>
            {
                dec.Content().ExtendVertical().Column(col =>
                {
                    col.Spacing(isLandscape ? 8 : 14);

                    // Top institutional trust pill
                    col.Item().AlignCenter().Row(r =>
                    {
                        r.Spacing(10);
                        if (model.OrganizationLogoBytes is { Length: > 0 })
                        {
                            r.AutoItem().AlignMiddle().Height(28).Image(model.OrganizationLogoBytes).FitHeight();
                        }

                        r.AutoItem().AlignMiddle()
                            .Background(badgeBg)
                            .Border(0.8f).BorderColor(secondaryAccent)
                            .PaddingHorizontal(14).PaddingVertical(4)
                            .Text($"★  {FormatTrustTierUpper(model.OrganizationTrustTier)}  •  {model.OrganizationName.ToUpperInvariant()}")
                            .FontSize(7.5f).Bold().LetterSpacing(0.08f).FontColor(primaryInk);
                    });

                    // Category ceremonial header
                    col.Item().AlignCenter().PaddingTop(4)
                        .Text(bannerText)
                        .FontFamily(Fonts.TimesNewRoman)
                        .FontSize(isLandscape ? 11.5f : 11f)
                        .LetterSpacing(0.18f)
                        .FontColor(primaryInk);

                    // Decorative small rule
                    col.Item().AlignCenter().Width(120).LineHorizontal(1f).LineColor(accent);

                    // Presentation lead
                    col.Item().AlignCenter().PaddingTop(isLandscape ? 10 : 18)
                        .Text(layout.Bilingual
                            ? "This distinction is proudly awarded to  /  Bu belge aşağıda adı geçen kişiye takdim edilmiştir"
                            : "This distinction is proudly awarded to")
                        .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(11).FontColor("#5B6475");

                    // Recipient name
                    col.Item().AlignCenter().PaddingTop(2)
                        .Text(model.RecipientName)
                        .FontFamily(Fonts.TimesNewRoman)
                        .FontSize(isLandscape ? 33 : 29)
                        .Bold()
                        .FontColor(primaryInk);

                    // Completion subtitle
                    col.Item().AlignCenter().PaddingTop(4)
                        .Text(layout.Bilingual
                            ? "for successfully fulfilling all requirements and verified assessments of"
                            : "for successfully completing all milestones and official verification requirements of")
                        .FontSize(9.5f).FontColor("#5B6475");

                    // Credential title
                    col.Item().AlignCenter().PaddingHorizontal(16)
                        .Text(model.Title)
                        .FontFamily(Fonts.TimesNewRoman)
                        .FontSize(isLandscape ? 18.5f : 17f)
                        .Bold()
                        .FontColor(primaryInk);

                    if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                    {
                        col.Item().AlignCenter()
                            .Text(layout.SecondaryTitle)
                            .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(12).FontColor("#5B6475");
                    }

                    // Honor strip (metadata + issued/valid dates)
                    col.Item().AlignCenter().PaddingTop(isLandscape ? 10 : 18)
                        .Background(cardBg).Border(0.75f).BorderColor(cardBorder)
                        .PaddingHorizontal(14).PaddingVertical(8)
                        .Row(strip =>
                        {
                            var cells = BuildKeyMetricCells(metadata, maxCount: 3);
                            for (var i = 0; i < cells.Count; i++)
                            {
                                if (i > 0)
                                {
                                    strip.ConstantItem(1).Height(26).Background(cardBorder);
                                }

                                var (label, val) = cells[i];
                                strip.AutoItem().PaddingHorizontal(14).Column(c =>
                                {
                                    c.Item().AlignCenter().Text(label.ToUpperInvariant())
                                        .FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor(secondaryAccent);
                                    c.Item().AlignCenter().PaddingTop(2).Text(val)
                                        .FontSize(9.5f).Bold().FontColor(primaryInk);
                                });
                            }
                        });
                });

                // Bottom deck pinned strictly on Page 1: Signer(s) | Scalloped Vector Seal | QR Verification Card
                dec.After().PaddingTop(10).Row(footer =>
                {
                    // Left: Signer(s)
                    footer.RelativeItem(4).AlignBottom().Row(signers =>
                    {
                        signers.Spacing(16);
                        if (model.PrimarySigner is not null)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.PrimarySigner, primaryInk, secondaryAccent, isDark: false));
                        }
                        else
                        {
                            signers.RelativeItem().Element(s => ComposeFallbackIssuerSigner(s, primaryInk, secondaryAccent, isDark: false));
                        }

                        if (model.SecondarySigner is not null && isLandscape)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.SecondarySigner, primaryInk, secondaryAccent, isDark: false));
                        }
                    });

                    // Center: Vector Scalloped Ed25519 Seal
                    footer.ConstantItem(74).AlignCenter().AlignBottom()
                        .Width(60).Height(60)
                        .Svg(BuildScallopedSealSvg(sealPrimary, sealCore));

                    // Right: Framed QR verification card
                    footer.RelativeItem(4).AlignRight().AlignBottom()
                        .Background("#FFFFFF").Border(0.75f).BorderColor(cardBorder)
                        .Padding(7)
                        .Row(qrBox =>
                        {
                            qrBox.Spacing(8);
                            qrBox.AutoItem().AlignMiddle().Column(info =>
                            {
                                info.Item().AlignRight().Text("SCAN TO VERIFY LIVE")
                                    .FontSize(6.5f).Bold().LetterSpacing(0.06f).FontColor(secondaryAccent);
                                info.Item().AlignRight().Text(model.DocumentCode)
                                    .FontSize(8.5f).Bold().FontColor(primaryInk);
                                info.Item().AlignRight().Text(ShortFingerprintLine())
                                    .FontSize(6.5f).FontColor("#64748B");
                                info.Item().AlignRight().Text(model.VerifiedDomain ?? model.BrandName)
                                    .FontSize(6.5f).FontColor("#64748B");
                            });

                            qrBox.ConstantItem(46).Height(46).Image(qrBytes).FitArea();
                        });
                });
            });
        }

        // ------------------------------------------------------------------
        // 2: SWISS EDITORIAL & EMERALD SEAL
        // ------------------------------------------------------------------
        private void ComposeSwissEditorial(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            var accent = ResolveOrDefault(layout.AccentColor, "#10B981", "#0F172A");

            if (!isLandscape)
            {
                // Portrait variant: Top obsidian architectural header + clean Swiss editorial body
                container.Decoration(dec =>
                {
                    dec.Before().Column(topCol =>
                    {
                        topCol.Item().Background("#0B1220").PaddingHorizontal(34).PaddingVertical(26).Row(top =>
                        {
                            top.RelativeItem().Row(left =>
                            {
                                left.Spacing(12);
                                left.ConstantItem(42).Height(42).Element(e => ComposeMonogramOrLogo(e, accent, "#0B1220"));
                                left.RelativeItem().AlignMiddle().Column(org =>
                                {
                                    org.Item().Text(model.OrganizationName).FontSize(14).Bold().FontColor(Colors.White);
                                    org.Item().Text(model.VerifiedDomain ?? model.OrganizationLegalName ?? model.BrandName)
                                        .FontSize(8.5f).FontColor("#94A3B8");
                                });
                            });

                            top.AutoItem().AlignMiddle().Element(p => ComposeDarkTrustPill(p, accent));
                        });

                        topCol.Item().Height(4).Background(accent);
                    });

                    dec.Content().ExtendVertical().Padding(36).Element(c => ComposeSwissMainBody(c, layout, metadata, accent, includeQrInFooter: true));
                });
                return;
            }

            // Landscape flagship: Wide Obsidian Left Spine + Clean Swiss White Right Canvas
            container.Row(row =>
            {
                // Left Obsidian Spine (218pt ~ 25.8% of 842pt)
                row.ConstantItem(218).Padding(24).Decoration(spineDec =>
                {
                    spineDec.Content().ExtendVertical().Column(spine =>
                    {
                        spine.Spacing(12);

                        spine.Item().Width(42).Height(42).Element(e => ComposeMonogramOrLogo(e, accent, "#0B1220"));

                        spine.Item().Column(org =>
                        {
                            org.Spacing(2);
                            org.Item().Text(model.OrganizationName).FontSize(13).Bold().FontColor(Colors.White);
                            if (!string.IsNullOrWhiteSpace(model.VerifiedDomain))
                            {
                                org.Item().Text(model.VerifiedDomain).FontSize(8.5f).FontColor("#94A3B8");
                            }
                        });

                        spine.Item().Element(p => ComposeDarkTrustPill(p, accent));

                        spine.Item().PaddingTop(8).LineHorizontal(0.5f).LineColor("#1E293B");

                        spine.Item().Column(meta =>
                        {
                            meta.Spacing(3);
                            meta.Item().Text("CREDENTIAL ID").FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor("#64748B");
                            meta.Item().Text(model.DocumentCode).FontSize(9.5f).Bold().FontColor(Colors.White);
                        });

                        spine.Item().Column(crypto =>
                        {
                            crypto.Spacing(3);
                            crypto.Item().Text("CRYPTOGRAPHY").FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor("#64748B");
                            crypto.Item().Text("Ed25519 + HMAC-SHA256").FontSize(8.5f).Bold().FontColor(accent);
                            crypto.Item().Text("W3C Verifiable Credential").FontSize(7.5f).FontColor("#94A3B8");
                            if (!string.IsNullOrWhiteSpace(model.PayloadSha256))
                            {
                                crypto.Item().Text(ShortFingerprintLine()).FontSize(7f).FontColor("#64748B");
                            }
                        });
                    });

                    // Crisp white QR dock pinned at bottom of spine
                    spineDec.After().Background("#111A2E").Border(0.6f).BorderColor("#1E293B").Padding(10).Row(qrDock =>
                    {
                        qrDock.Spacing(9);
                        qrDock.ConstantItem(52).Height(52).Background(Colors.White).Padding(3).Image(qrBytes).FitArea();
                        qrDock.RelativeItem().AlignMiddle().Column(info =>
                        {
                            info.Item().Text("LIVE VERIFY").FontSize(7.5f).Bold().FontColor(Colors.White);
                            info.Item().Text("Scan QR to audit signature live").FontSize(7).FontColor("#94A3B8");
                            info.Item().PaddingTop(2).Text(model.BrandName).FontSize(6.5f).FontColor(accent);
                        });
                    });
                });

                // Right Crisp Swiss Canvas
                row.RelativeItem().PaddingHorizontal(38).PaddingVertical(32)
                    .Element(c => ComposeSwissMainBody(c, layout, metadata, accent, includeQrInFooter: false));
            });
        }

        private void ComposeSwissMainBody(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            string accent,
            bool includeQrInFooter)
        {
            container.Decoration(dec =>
            {
                dec.Content().ExtendVertical().Column(col =>
                {
                    col.Spacing(10);

                    // Top header line
                    col.Item().Row(top =>
                    {
                        top.RelativeItem().Text($"VERIFIED {FormatCategoryLabel(model.Category).ToUpperInvariant()}")
                            .FontSize(8.5f).Bold().LetterSpacing(0.14f).FontColor(accent);
                        top.AutoItem().Text($"ISSUED {model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant()}")
                            .FontSize(8).SemiBold().LetterSpacing(0.06f).FontColor("#64748B");
                    });

                    col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");

                    col.Item().PaddingTop(14).Text(layout.Bilingual ? "AWARDED TO / VERİLEN KİŞİ" : "AWARDED TO")
                        .FontSize(8.5f).Bold().LetterSpacing(0.12f).FontColor("#64748B");

                    col.Item().Text(model.RecipientName)
                        .FontSize(30).Bold().FontColor("#0F172A");

                    col.Item().PaddingTop(6).Text(model.Title)
                        .FontSize(17).Bold().FontColor("#1E293B");

                    if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                    {
                        col.Item().Text(layout.SecondaryTitle)
                            .FontSize(11.5f).Italic().FontColor("#475569");
                    }

                    if (!string.IsNullOrWhiteSpace(model.OrganizationLegalName))
                    {
                        col.Item().Text($"Issued & cryptographically attested by {model.OrganizationLegalName}.")
                            .FontSize(9.5f).FontColor("#64748B");
                    }

                    // Swiss metric row
                    var cells = BuildKeyMetricCells(metadata, maxCount: 3);
                    col.Item().PaddingTop(14).BorderTop(0.75f).BorderBottom(0.75f).BorderColor("#E2E8F0")
                        .PaddingVertical(12)
                        .Row(grid =>
                        {
                            grid.Spacing(18);
                            foreach (var (k, v) in cells)
                            {
                                grid.RelativeItem().Column(c =>
                                {
                                    c.Item().Text(k.ToUpperInvariant()).FontSize(7).Bold().LetterSpacing(0.08f).FontColor("#64748B");
                                    c.Item().PaddingTop(3).Text(v).FontSize(10.5f).Bold().FontColor("#0F172A");
                                });
                            }
                        });
                });

                // Bottom Signers (+ optional QR in Portrait) pinned strictly on Page 1
                dec.After().PaddingTop(10).Row(footer =>
                {
                    footer.RelativeItem(3).AlignBottom().Row(signers =>
                    {
                        signers.Spacing(24);
                        if (model.PrimarySigner is not null)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.PrimarySigner, "#0F172A", "#CBD5E1", isDark: false));
                        }
                        else
                        {
                            signers.RelativeItem().Element(s => ComposeFallbackIssuerSigner(s, "#0F172A", "#CBD5E1", isDark: false));
                        }

                        if (model.SecondarySigner is not null)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.SecondarySigner, "#0F172A", "#CBD5E1", isDark: false));
                        }
                    });

                    if (includeQrInFooter)
                    {
                        footer.AutoItem().AlignRight().AlignBottom().Row(qr =>
                        {
                            qr.Spacing(8);
                            qr.AutoItem().AlignMiddle().Column(info =>
                            {
                                info.Item().AlignRight().Text(model.DocumentCode).FontSize(8.5f).Bold().FontColor("#0F172A");
                                info.Item().AlignRight().Text(ShortFingerprintLine()).FontSize(6.5f).FontColor("#64748B");
                            });
                            qr.ConstantItem(52).Height(52).Border(0.5f).BorderColor("#E2E8F0").Padding(2).Image(qrBytes).FitArea();
                        });
                    }
                    else
                    {
                        footer.AutoItem().AlignRight().AlignBottom().Column(seal =>
                        {
                            seal.Item().AlignRight().Text($"SEALED BY {model.BrandName.ToUpperInvariant()}")
                                .FontSize(7).Bold().LetterSpacing(0.08f).FontColor("#64748B");
                            seal.Item().AlignRight().Text(ShortFingerprintLine())
                                .FontSize(7).FontColor("#94A3B8");
                        });
                    }
                });
            });
        }

        // ------------------------------------------------------------------
        // 3 & 9: SOVEREIGN OBSIDIAN PLATINUM + MIDNIGHT CYBER SAPPHIRE
        // ------------------------------------------------------------------
        private void ComposeDarkLuxury(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape,
            bool isCyber)
        {
            var accent = isCyber
                ? ResolveOrDefault(layout.AccentColor, "#38BDF8", "#0F172A")
                : ResolveOrDefault(layout.AccentColor, "#E5C77B", "#0F172A");

            var cardBg = isCyber ? "#0D1526" : "#111827";
            var cardBorder = isCyber ? "#1E3A5F" : "#273145";
            var mutedText = "#94A3B8";
            var padX = isLandscape ? 50f : 40f;
            var padY = isLandscape ? 38f : 48f;

            container.PaddingHorizontal(padX).PaddingVertical(padY).Decoration(dec =>
            {
                dec.Content().ExtendVertical().Column(col =>
                {
                    col.Spacing(isLandscape ? 12 : 16);

                    // Top header: Monogram + Org Info + Right Accreditation Pill
                    col.Item().Row(header =>
                    {
                        header.RelativeItem().Row(left =>
                        {
                            left.Spacing(12);
                            left.ConstantItem(38).Height(38).Element(e => ComposeMonogramOrLogo(e, accent, "#090D16"));
                            left.RelativeItem().AlignMiddle().Column(org =>
                            {
                                org.Item().Text(model.OrganizationName.ToUpperInvariant())
                                    .FontSize(12).Bold().LetterSpacing(0.06f).FontColor(Colors.White);
                                org.Item().Text($"{model.VerifiedDomain ?? model.BrandName}  •  {FormatTrustTierUpper(model.OrganizationTrustTier)}")
                                    .FontSize(8).FontColor(mutedText);
                            });
                        });

                        header.AutoItem().AlignMiddle()
                            .Background(cardBg).Border(0.75f).BorderColor(accent)
                            .PaddingHorizontal(12).PaddingVertical(5)
                            .Text(isCyber
                                ? $"// {FormatCategoryLabel(model.Category).ToUpperInvariant()}"
                                : $"★  {FormatCategoryLabel(model.Category).ToUpperInvariant()}")
                            .FontSize(7.5f).Bold().LetterSpacing(0.1f).FontColor(accent);
                    });

                    col.Item().PaddingTop(isLandscape ? 14 : 24)
                        .Text(isCyber
                            ? "CRYPTOGRAPHICALLY VERIFIED // ED25519 + HMAC-SHA256"
                            : "CRYPTOGRAPHICALLY SEALED CREDENTIAL")
                        .FontSize(8).Bold().LetterSpacing(0.18f).FontColor(accent);

                    col.Item().Text(model.RecipientName)
                        .FontSize(isLandscape ? 33 : 29).Bold().FontColor(Colors.White);

                    col.Item().Text(model.Title)
                        .FontSize(isLandscape ? 17 : 15.5f).SemiBold().FontColor("#E2E8F0");

                    if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                    {
                        col.Item().Text(layout.SecondaryTitle)
                            .FontSize(11).Italic().FontColor(mutedText);
                    }

                    col.Item().Text(layout.Bilingual
                            ? "Verified issuance backed by deterministic canonical JSON, asymmetric Ed25519 signature, and live revocation status proof."
                            : "Verified credential issued with tamper-evident canonical hashing, asymmetric Ed25519 signing, and live revocation verification.")
                        .FontSize(9.5f).LineHeight(1.35f).FontColor(mutedText);

                    // Frosted Dark Glass Attribute Cards + Proof Valid Card
                    col.Item().PaddingTop(8).Row(cards =>
                    {
                        cards.Spacing(10);
                        var items = BuildKeyMetricCells(metadata, maxCount: isLandscape ? 3 : 2);
                        foreach (var (k, v) in items)
                        {
                            cards.RelativeItem().Background(cardBg).Border(0.75f).BorderColor(cardBorder)
                                .PaddingHorizontal(12).PaddingVertical(9).Column(c =>
                                {
                                    c.Item().Text(k.ToUpperInvariant()).FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor(mutedText);
                                    c.Item().PaddingTop(3).Text(v).FontSize(10).Bold().FontColor(Colors.White);
                                });
                        }

                        cards.RelativeItem().Background("#092420").Border(0.75f).BorderColor("#10B981")
                            .PaddingHorizontal(12).PaddingVertical(9).Column(c =>
                            {
                                c.Item().Text("SIGNATURE PROOF").FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor("#6EE7B7");
                                c.Item().PaddingTop(3).Text("Ed25519 VALID").FontSize(10).Bold().FontColor("#34D399");
                            });
                    });
                });

                // Footer pinned on Page 1: Signers + Crisp White-Framed QR Dock
                dec.After().PaddingTop(10).Row(footer =>
                {
                    footer.RelativeItem(3).AlignBottom().Row(signers =>
                    {
                        signers.Spacing(22);
                        if (model.PrimarySigner is not null)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.PrimarySigner, "#FFFFFF", accent, isDark: true));
                        }
                        else
                        {
                            signers.RelativeItem().Element(s => ComposeFallbackIssuerSigner(s, "#FFFFFF", accent, isDark: true));
                        }

                        if (model.SecondarySigner is not null && isLandscape)
                        {
                            signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.SecondarySigner, "#FFFFFF", accent, isDark: true));
                        }
                    });

                    footer.AutoItem().AlignRight().AlignBottom()
                        .Background(cardBg).Border(0.75f).BorderColor(cardBorder).Padding(9)
                        .Row(qrBox =>
                        {
                            qrBox.Spacing(10);
                            qrBox.AutoItem().AlignMiddle().Column(info =>
                            {
                                info.Item().AlignRight().Text("LIVE VERIFICATION")
                                    .FontSize(7).Bold().LetterSpacing(0.08f).FontColor(accent);
                                info.Item().AlignRight().Text(model.DocumentCode)
                                    .FontSize(9).Bold().FontColor(Colors.White);
                                info.Item().AlignRight().Text("JWKS • W3C VC 2.0")
                                    .FontSize(6.5f).FontColor(mutedText);
                            });

                            qrBox.ConstantItem(52).Height(52).Background(Colors.White).Padding(3).Image(qrBytes).FitArea();
                        });
                });
            });
        }

        // ------------------------------------------------------------------
        // 4: OFFICIAL SECURITY GUILLOCHÉ
        // ------------------------------------------------------------------
        private void ComposeOfficialGuilloche(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            var navy = ResolveOrDefault(layout.AccentColor, "#0E2A47", "#0F172A");

            container.Padding(20).Decoration(outer =>
            {
                // Top Navy Security Band (layered cleanly over the guilloché wave SVG in background)
                outer.Before().Height(isLandscape ? 86 : 96).PaddingHorizontal(24).PaddingVertical(16).Row(header =>
                {
                    header.RelativeItem().Row(left =>
                    {
                        left.Spacing(12);
                        left.ConstantItem(44).Height(44).Element(e => ComposeMonogramOrLogo(e, "#FFFFFF", navy));
                        left.RelativeItem().AlignMiddle().Column(c =>
                        {
                            c.Item().Text(model.OrganizationName.ToUpperInvariant())
                                .FontSize(14).Bold().LetterSpacing(0.04f).FontColor(Colors.White);
                            c.Item().Text(model.OrganizationLegalName ?? model.VerifiedDomain ?? "Official Institutional Record")
                                .FontSize(8.5f).FontColor("#CBD5E1");
                        });
                    });

                    header.AutoItem().AlignMiddle().Column(right =>
                    {
                        right.Item().AlignRight().Background(Colors.White).PaddingHorizontal(10).PaddingVertical(4)
                            .Text(model.DocumentCode).FontSize(10).Bold().FontColor(navy);
                        right.Item().AlignRight().PaddingTop(4)
                            .Text(layout.Bilingual ? "RESMİ YETKİ BELGESİ • OFFICIAL ACCREDITATION" : "OFFICIAL AUTHORIZATION RECORD")
                            .FontSize(6.5f).Bold().LetterSpacing(0.08f).FontColor("#CBD5E1");
                    });
                });

                // Main Body
                outer.Content().ExtendVertical().PaddingHorizontal(26).PaddingTop(22).Column(col =>
                {
                    col.Spacing(12);

                    // Title + Active Status Pill
                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(FormatCategoryLabel(model.Category).ToUpperInvariant())
                                .FontSize(8.5f).Bold().LetterSpacing(0.1f).FontColor(navy);
                            c.Item().Text(model.Title).FontSize(isLandscape ? 19 : 17).Bold().FontColor("#0F172A");
                            if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                            {
                                c.Item().Text(layout.SecondaryTitle).FontSize(11).Italic().FontColor("#475569");
                            }
                        });

                        r.AutoItem().AlignMiddle()
                            .Background("#ECFDF5").Border(0.75f).BorderColor("#10B981")
                            .PaddingHorizontal(10).PaddingVertical(4)
                            .Text(FormatTrustTierUpper(model.OrganizationTrustTier))
                            .FontSize(7.5f).Bold().FontColor("#047857");
                    });

                    // Authorized Entity Spotlight Box
                    col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(14).Row(box =>
                    {
                        box.ConstantItem(4).Background(navy);
                        box.ConstantItem(12);
                        box.RelativeItem().Column(info =>
                        {
                            info.Spacing(3);
                            info.Item().Text(layout.Bilingual
                                    ? "AUTHORIZED ENTITY / YETKİLENDİRİLEN KURUM VEYA KİŞİ"
                                    : "AUTHORIZED ENTITY / RECIPIENT")
                                .FontSize(7.5f).Bold().LetterSpacing(0.08f).FontColor("#64748B");
                            info.Item().Text(model.RecipientName).FontSize(20).Bold().FontColor("#0F172A");
                            info.Item().Text(BuildDateLine()).FontSize(9).FontColor("#334155");
                        });
                    });

                    // 4-Column Structured Specification Grid
                    var specs = BuildKeyMetricCells(metadata, maxCount: 4);
                    col.Item().Border(0.75f).BorderColor("#E2E8F0").Row(grid =>
                    {
                        for (var i = 0; i < specs.Count; i++)
                        {
                            if (i > 0)
                            {
                                grid.ConstantItem(0.75f).Background("#E2E8F0");
                            }

                            var (k, v) = specs[i];
                            grid.RelativeItem().PaddingHorizontal(10).PaddingVertical(9).Column(c =>
                            {
                                c.Item().Text(k.ToUpperInvariant()).FontSize(6.5f).Bold().LetterSpacing(0.06f).FontColor("#64748B");
                                c.Item().PaddingTop(3).Text(v).FontSize(9.5f).Bold().FontColor("#0F172A");
                            });
                        }
                    });
                });

                outer.After().PaddingHorizontal(26).PaddingBottom(20).Column(foot =>
                {
                    foot.Spacing(8);
                    foot.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");
                    foot.Item().Element(f => ComposeStandardLuxuryFooter(f, navy, isDark: false));
                });
            });
        }

        // ------------------------------------------------------------------
        // 5: EXECUTIVE COMPLIANCE LETTERHEAD (HR / OHS)
        // ------------------------------------------------------------------
        private void ComposeExecutiveLetterhead(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            var accent = ResolveOrDefault(layout.AccentColor, "#1E3A5F", "#0F172A");
            var padX = isLandscape ? 42f : 38f;
            var padY = isLandscape ? 32f : 40f;

            container.PaddingHorizontal(padX).PaddingVertical(padY).Decoration(dec =>
            {
                dec.Content().ExtendVertical().Column(col =>
                {
                    col.Spacing(isLandscape ? 10 : 14);

                    // Formal executive letterhead bar
                    col.Item().Row(head =>
                    {
                        head.RelativeItem().Row(left =>
                        {
                            left.Spacing(12);
                            left.ConstantItem(42).Height(42).Element(e => ComposeMonogramOrLogo(e, accent, "#FFFFFF"));
                            left.RelativeItem().AlignMiddle().Column(c =>
                            {
                                c.Item().Text(model.OrganizationName).FontSize(14.5f).Bold().FontColor(accent);
                                if (!string.IsNullOrWhiteSpace(model.OrganizationLegalName))
                                {
                                    c.Item().Text(model.OrganizationLegalName).FontSize(8.5f).FontColor("#475569");
                                }
                                if (!string.IsNullOrWhiteSpace(model.VerifiedDomain))
                                {
                                    c.Item().Text(model.VerifiedDomain).FontSize(8).FontColor("#64748B");
                                }
                            });
                        });

                        head.AutoItem().AlignRight().AlignMiddle().Column(right =>
                        {
                            right.Item().AlignRight().Element(b => ComposeLightTrustPill(b, accent));
                            right.Item().AlignRight().PaddingTop(4)
                                .Text($"REF: {model.DocumentCode}").FontSize(8.5f).Bold().FontColor("#0F172A");
                        });
                    });

                    col.Item().LineHorizontal(1.5f).LineColor(accent);

                    col.Item().PaddingTop(4).Column(titleBox =>
                    {
                        titleBox.Spacing(3);
                        titleBox.Item().Text(FormatCategoryLabel(model.Category).ToUpperInvariant())
                            .FontSize(8).Bold().LetterSpacing(0.12f).FontColor(accent);
                        titleBox.Item().Text(model.Title).FontSize(18).Bold().FontColor("#0F172A");
                        if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                        {
                            titleBox.Item().Text(layout.SecondaryTitle).FontSize(11).Italic().FontColor("#475569");
                        }
                    });

                    // Attestation box
                    col.Item().Background("#F8FAFC").BorderLeft(3).BorderColor(accent).PaddingHorizontal(14).PaddingVertical(10)
                        .Text(layout.Bilingual
                            ? $"This official compliance record certifies that {model.RecipientName} has completed all mandatory requirements for \"{model.Title}\" issued by {model.OrganizationName}. / İşbu resmi kayıt, {model.RecipientName} adına \"{model.Title}\" yükümlülüklerinin tamamlandığını teyit eder."
                            : $"This official compliance record certifies that {model.RecipientName} has fulfilled all mandatory requirements associated with \"{model.Title}\" as attested by {model.OrganizationName}.")
                        .FontSize(10).LineHeight(1.45f).FontColor("#1E293B");

                    // Structured zebra compliance table
                    col.Item().Border(0.75f).BorderColor("#CBD5E1").Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(1.2f);
                            cols.RelativeColumn(2.2f);
                        });

                        var rows = new List<(string Label, string Value)>
                        {
                            ("Recipient / Belge Sahibi", model.RecipientName),
                            ("Category / Kategori", FormatCategoryLabel(model.Category)),
                            ("Issued Date (UTC)", model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture))
                        };

                        if (model.ExpiresAtUtc.HasValue)
                        {
                            rows.Add(("Valid Until (UTC)", model.ExpiresAtUtc.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)));
                        }

                        foreach (var (k, v) in metadata.Take(isLandscape ? 4 : 6))
                        {
                            rows.Add((HumanizeKey(k), v));
                        }

                        for (var i = 0; i < rows.Count; i++)
                        {
                            var bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                            var (lbl, val) = rows[i];
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0")
                                .PaddingHorizontal(12).PaddingVertical(7)
                                .Text(lbl).FontSize(8.5f).Bold().FontColor("#475569");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0")
                                .PaddingHorizontal(12).PaddingVertical(7)
                                .Text(val).FontSize(9.5f).SemiBold().FontColor("#0F172A");
                        }
                    });
                });

                dec.After().PaddingTop(10).Column(foot =>
                {
                    foot.Spacing(8);
                    foot.Item().LineHorizontal(0.75f).LineColor("#CBD5E1");
                    foot.Item().Element(f => ComposeStandardLuxuryFooter(f, accent, isDark: false));
                });
            });
        }

        // ------------------------------------------------------------------
        // 8: ARCTIC CALIBRATION (ISO / METROLOGY / WARRANTY)
        // ------------------------------------------------------------------
        private void ComposeArcticCalibration(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            var steel = ResolveOrDefault(layout.AccentColor, "#0C4A6E", "#0F172A");

            container.Padding(20).Decoration(outer =>
            {
                // Top Technical Steel Blueprint Header
                outer.Before().Height(isLandscape ? 78 : 88).PaddingHorizontal(24).PaddingVertical(14).Row(head =>
                {
                    head.RelativeItem().Row(left =>
                    {
                        left.Spacing(12);
                        left.ConstantItem(40).Height(40).Element(e => ComposeMonogramOrLogo(e, "#38BDF8", steel));
                        left.RelativeItem().AlignMiddle().Column(c =>
                        {
                            c.Item().Text("CALIBRATION & TECHNICAL INSPECTION CERTIFICATE")
                                .FontSize(7.5f).Bold().LetterSpacing(0.14f).FontColor("#7DD3FC");
                            c.Item().Text(model.OrganizationName).FontSize(14).Bold().FontColor(Colors.White);
                            c.Item().Text(model.VerifiedDomain ?? model.OrganizationLegalName ?? model.BrandName)
                                .FontSize(8).FontColor("#BAE6FD");
                        });
                    });

                    head.AutoItem().AlignMiddle().Column(right =>
                    {
                        right.Item().AlignRight().Background("#082F49").Border(0.75f).BorderColor("#38BDF8")
                            .PaddingHorizontal(10).PaddingVertical(4)
                            .Text(model.DocumentCode).FontSize(9.5f).Bold().FontColor("#E0F2FE");
                        right.Item().AlignRight().PaddingTop(4)
                            .Text($"ISO TRACEABLE • {model.IssuedAtUtc:yyyy-MM-dd}")
                            .FontSize(7).FontColor("#BAE6FD");
                    });
                });

                // Body
                outer.Content().ExtendVertical().PaddingHorizontal(26).PaddingTop(20).Column(col =>
                {
                    col.Spacing(12);

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(model.Title).FontSize(17.5f).Bold().FontColor("#0F172A");
                            if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                            {
                                c.Item().Text(layout.SecondaryTitle).FontSize(10.5f).Italic().FontColor("#475569");
                            }
                        });
                        r.AutoItem().AlignMiddle()
                            .Background("#E0F2FE").Border(0.75f).BorderColor("#0284C7")
                            .PaddingHorizontal(10).PaddingVertical(4)
                            .Text("CONFORMANCE PASSED").FontSize(7.5f).Bold().FontColor("#0369A1");
                    });

                    // Client / Equipment Owner Bar
                    col.Item().Background("#F0F9FF").Border(0.75f).BorderColor("#BAE6FD").Padding(12).Row(bar =>
                    {
                        bar.RelativeItem(2).Column(c =>
                        {
                            c.Item().Text("CLIENT / ASSET OWNER").FontSize(7).Bold().LetterSpacing(0.08f).FontColor("#0369A1");
                            c.Item().PaddingTop(2).Text(model.RecipientName).FontSize(15).Bold().FontColor("#0F172A");
                        });

                        bar.RelativeItem(1).AlignRight().Column(c =>
                        {
                            c.Item().AlignRight().Text("NEXT CALIBRATION DUE").FontSize(7).Bold().LetterSpacing(0.08f).FontColor("#0369A1");
                            c.Item().AlignRight().PaddingTop(2)
                                .Text(model.ExpiresAtUtc?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "N/A")
                                .FontSize(12).Bold().FontColor(steel);
                        });
                    });

                    // Technical Telemetry Spec Table
                    col.Item().Border(0.75f).BorderColor("#CBD5E1").Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(1.2f);
                            cols.RelativeColumn(2f);
                        });

                        var rows = new List<(string Label, string Value)>
                        {
                            ("Certificate Code", model.DocumentCode),
                            ("Calibration Date (UTC)", model.IssuedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                            ("Cryptographic Algorithm", "Ed25519 + HMAC-SHA256")
                        };

                        foreach (var (k, v) in metadata.Take(isLandscape ? 4 : 6))
                        {
                            rows.Add((HumanizeKey(k), v));
                        }

                        for (var i = 0; i < rows.Count; i++)
                        {
                            var bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                            var (k, v) = rows[i];
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0")
                                .PaddingHorizontal(10).PaddingVertical(6.5f)
                                .Text(k.ToUpperInvariant()).FontSize(7.5f).Bold().FontColor("#475569");
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0")
                                .PaddingHorizontal(10).PaddingVertical(6.5f)
                                .Text(v).FontSize(9.5f).SemiBold().FontColor("#0F172A");
                        }
                    });
                });

                outer.After().PaddingHorizontal(26).PaddingBottom(20).Column(foot =>
                {
                    foot.Spacing(8);
                    foot.Item().LineHorizontal(0.75f).LineColor("#CBD5E1");
                    foot.Item().Element(f => ComposeStandardLuxuryFooter(f, steel, isDark: false));
                });
            });
        }

        // ------------------------------------------------------------------
        // 10: MINIMAL IVORY ATELIER (MUSEUM EDITORIAL)
        // ------------------------------------------------------------------
        private void ComposeMinimalAtelier(
            IContainer container,
            ParsedLayoutOptions layout,
            IReadOnlyList<(string Key, string Value)> metadata,
            bool isLandscape)
        {
            var ink = ResolveOrDefault(layout.AccentColor, "#18181B", "#0F172A");
            var padX = isLandscape ? 56f : 48f;
            var padY = isLandscape ? 42f : 56f;

            container.PaddingHorizontal(padX).PaddingVertical(padY).Decoration(dec =>
            {
                dec.Content().ExtendVertical().Column(col =>
                {
                    col.Spacing(isLandscape ? 12 : 18);

                    // Minimalist gallery header
                    col.Item().Row(head =>
                    {
                        head.RelativeItem().Column(c =>
                        {
                            c.Item().Text(model.OrganizationName.ToUpperInvariant())
                                .FontSize(10).Bold().LetterSpacing(0.18f).FontColor(ink);
                            if (!string.IsNullOrWhiteSpace(model.VerifiedDomain))
                            {
                                c.Item().Text(model.VerifiedDomain).FontSize(8).FontColor("#71717A");
                            }
                        });

                        head.AutoItem().AlignRight().Text(model.DocumentCode)
                            .FontSize(8.5f).SemiBold().LetterSpacing(0.1f).FontColor("#52525B");
                    });

                    col.Item().LineHorizontal(0.5f).LineColor("#D4D4D8");

                    // Generous vertical poise
                    col.Item().PaddingTop(isLandscape ? 16 : 34)
                        .Text(FormatCategoryLabel(model.Category).ToUpperInvariant())
                        .FontSize(8).Bold().LetterSpacing(0.22f).FontColor("#71717A");

                    col.Item().Text(model.RecipientName)
                        .FontFamily(Fonts.TimesNewRoman).FontSize(isLandscape ? 36 : 34).Bold().FontColor(ink);

                    col.Item().Width(56).LineHorizontal(1.25f).LineColor(ink);

                    col.Item().PaddingTop(4).Text(model.Title)
                        .FontFamily(Fonts.TimesNewRoman).FontSize(isLandscape ? 18 : 17).FontColor("#27272A");

                    if (layout.Bilingual && !string.IsNullOrWhiteSpace(layout.SecondaryTitle))
                    {
                        col.Item().Text(layout.SecondaryTitle)
                            .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(12).FontColor("#71717A");
                    }

                    // Minimalist attribute list
                    var cells = BuildKeyMetricCells(metadata, maxCount: 3);
                    col.Item().PaddingTop(isLandscape ? 12 : 20).Row(row =>
                    {
                        row.Spacing(28);
                        foreach (var (k, v) in cells)
                        {
                            row.AutoItem().Column(c =>
                            {
                                c.Item().Text(k.ToUpperInvariant()).FontSize(6.5f).Bold().LetterSpacing(0.14f).FontColor("#71717A");
                                c.Item().PaddingTop(2).Text(v).FontSize(10).SemiBold().FontColor(ink);
                            });
                        }
                    });
                });

                // Ultra-clean Atelier footer pinned strictly on Page 1
                dec.After().PaddingTop(10).Column(foot =>
                {
                    foot.Spacing(8);
                    foot.Item().LineHorizontal(0.5f).LineColor("#D4D4D8");
                    foot.Item().Row(footer =>
                    {
                        footer.RelativeItem(4).AlignBottom().Row(signers =>
                        {
                            signers.Spacing(22);
                            if (model.PrimarySigner is not null)
                            {
                                signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.PrimarySigner, ink, "#A1A1AA", isDark: false));
                            }
                            else
                            {
                                signers.RelativeItem().Element(s => ComposeFallbackIssuerSigner(s, ink, "#A1A1AA", isDark: false));
                            }

                            if (model.SecondarySigner is not null && isLandscape)
                            {
                                signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.SecondarySigner, ink, "#A1A1AA", isDark: false));
                            }
                        });

                        footer.ConstantItem(58).AlignCenter().AlignBottom()
                            .Width(48).Height(48)
                            .Svg(BuildScallopedSealSvg(ink, "#FAF8F5"));

                        footer.RelativeItem(3).AlignRight().AlignBottom().Row(qr =>
                        {
                            qr.Spacing(8);
                            qr.AutoItem().AlignMiddle().Column(info =>
                            {
                                info.Item().AlignRight().Text("VERIFY LIVE").FontSize(6.5f).Bold().LetterSpacing(0.12f).FontColor("#52525B");
                                info.Item().AlignRight().Text(ShortFingerprintLine()).FontSize(6.5f).FontColor("#71717A");
                                info.Item().AlignRight().Text(model.BrandName).FontSize(6.5f).FontColor("#A1A1AA");
                            });
                            qr.ConstantItem(48).Height(48).Border(0.5f).BorderColor("#D4D4D8").Background(Colors.White).Padding(2).Image(qrBytes).FitArea();
                        });
                    });
                });
            });
        }

        // ------------------------------------------------------------------
        // CUSTOM BACKGROUND OVERLAY (UNTOUCHED CONTRACT)
        // ------------------------------------------------------------------
        private void ComposeCustomOverlay(
            IContainer container,
            PageSize pageSize,
            string accentHex,
            IReadOnlyList<(string Key, string Value)> metadata)
        {
            var tokenMap = BuildTokenDictionary(metadata);
            var fields = ParseOverlayFields(model.LayoutConfigJson);

            container.Layers(layers =>
            {
                layers.PrimaryLayer().Width(pageSize.Width).Height(pageSize.Height);

                if (fields.Count == 0)
                {
                    layers.Layer().Padding(36).AlignCenter().AlignMiddle().Column(col =>
                    {
                        col.Spacing(8);
                        col.Item().AlignCenter().Text(model.Title).FontSize(22).Bold().FontColor(accentHex);
                        col.Item().AlignCenter().Text(model.RecipientName).FontSize(28).Bold().FontColor("#0F172A");
                        col.Item().AlignCenter().Text(model.DocumentCode).FontSize(11).FontColor("#475569");
                    });

                    layers.Layer().AlignBottom().AlignRight().Padding(24).Width(76).Height(76).Image(qrBytes);
                    return;
                }

                foreach (var field in fields)
                {
                    var xPt = (float)(Math.Clamp(field.XPercent, 0, 95) / 100.0 * pageSize.Width);
                    var yPt = (float)(Math.Clamp(field.YPercent, 0, 95) / 100.0 * pageSize.Height);
                    var wPt = (float)(Math.Clamp(field.WidthPercent, 5, 100) / 100.0 * pageSize.Width);
                    var fontSize = Math.Clamp(field.FontSize, 8, 72);
                    var colorHex = SanitizeHexColor(field.Color, "#0F172A");

                    if (string.Equals(field.Token, "{{QrCode}}", StringComparison.OrdinalIgnoreCase))
                    {
                        layers.Layer().TranslateX(xPt).TranslateY(yPt).Width(wPt).Height(wPt).Image(qrBytes).FitArea();
                        continue;
                    }

                    if (string.Equals(field.Token, "{{OrgLogo}}", StringComparison.OrdinalIgnoreCase) &&
                        model.OrganizationLogoBytes is { Length: > 0 })
                    {
                        layers.Layer().TranslateX(xPt).TranslateY(yPt).Width(wPt).Image(model.OrganizationLogoBytes).FitWidth();
                        continue;
                    }

                    if (string.Equals(field.Token, "{{Signature1}}", StringComparison.OrdinalIgnoreCase) &&
                        model.PrimarySigner?.SignatureImageBytes is { Length: > 0 })
                    {
                        layers.Layer().TranslateX(xPt).TranslateY(yPt).Width(wPt).Image(model.PrimarySigner.SignatureImageBytes).FitWidth();
                        continue;
                    }

                    if (string.Equals(field.Token, "{{Signature2}}", StringComparison.OrdinalIgnoreCase) &&
                        model.SecondarySigner?.SignatureImageBytes is { Length: > 0 })
                    {
                        layers.Layer().TranslateX(xPt).TranslateY(yPt).Width(wPt).Image(model.SecondarySigner.SignatureImageBytes).FitWidth();
                        continue;
                    }

                    var resolvedText = ResolveTokenText(field.Token, tokenMap);
                    if (string.IsNullOrWhiteSpace(resolvedText))
                    {
                        continue;
                    }

                    layers.Layer().TranslateX(xPt).TranslateY(yPt).Width(wPt).Element(box =>
                    {
                        var aligned = field.TextAlign?.ToLowerInvariant() switch
                        {
                            "center" => box.AlignCenter(),
                            "right" => box.AlignRight(),
                            _ => box.AlignLeft()
                        };

                        var text = aligned.Text(resolvedText).FontSize(fontSize).FontColor(colorHex);
                        if (string.Equals(field.FontWeight, "bold", StringComparison.OrdinalIgnoreCase))
                        {
                            text.Bold();
                        }
                        else if (string.Equals(field.FontWeight, "semibold", StringComparison.OrdinalIgnoreCase))
                        {
                            text.SemiBold();
                        }
                    });
                }
            });
        }

        // ------------------------------------------------------------------
        // SHARED COMPOSABLE COMPONENTS
        // ------------------------------------------------------------------
        private void ComposeStandardLuxuryFooter(IContainer container, string accent, bool isDark)
        {
            var primaryInk = isDark ? "#FFFFFF" : "#0F172A";
            var ruleColor = isDark ? "#334155" : "#94A3B8";

            container.Row(footer =>
            {
                footer.RelativeItem(2).AlignBottom().Row(signers =>
                {
                    signers.Spacing(22);
                    if (model.PrimarySigner is not null)
                    {
                        signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.PrimarySigner, primaryInk, ruleColor, isDark));
                    }
                    else
                    {
                        signers.RelativeItem().Element(s => ComposeFallbackIssuerSigner(s, primaryInk, ruleColor, isDark));
                    }

                    if (model.SecondarySigner is not null)
                    {
                        signers.RelativeItem().Element(s => ComposeLuxurySigner(s, model.SecondarySigner, primaryInk, ruleColor, isDark));
                    }
                });

                footer.RelativeItem(1).AlignRight().AlignBottom().Row(qrRow =>
                {
                    qrRow.Spacing(8);
                    qrRow.RelativeItem().AlignRight().AlignMiddle().Column(info =>
                    {
                        info.Item().AlignRight().Text("SCAN TO VERIFY LIVE").FontSize(7f).Bold().LetterSpacing(0.06f).FontColor(accent);
                        info.Item().AlignRight().Text(model.DocumentCode).FontSize(8.5f).Bold().FontColor(primaryInk);
                        info.Item().AlignRight().Text(ShortFingerprintLine()).FontSize(6.5f).FontColor("#64748B");
                        info.Item().AlignRight().Text(model.BrandName).FontSize(6.5f).FontColor("#94A3B8");
                    });

                    qrRow.ConstantItem(56).Height(56).Background(Colors.White).Border(0.5f).BorderColor("#CBD5E1").Padding(2).Image(qrBytes).FitArea();
                });
            });
        }

        private static void ComposeLuxurySigner(
            IContainer container,
            SignerRenderSnapshot signer,
            string inkColor,
            string lineColor,
            bool isDark)
        {
            container.Column(col =>
            {
                col.Spacing(2);
                if (signer.SignatureImageBytes is { Length: > 0 })
                {
                    col.Item().Height(28).Image(signer.SignatureImageBytes).FitHeight();
                }
                else
                {
                    col.Item().Height(22).AlignBottom()
                        .Text(signer.FullName)
                        .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(13)
                        .FontColor(isDark ? "#E5C77B" : "#475569");
                }

                col.Item().LineHorizontal(0.75f).LineColor(lineColor);
                col.Item().PaddingTop(2).Text(signer.FullName).FontSize(9).Bold().FontColor(inkColor);
                col.Item().Text(signer.Title).FontSize(7.5f).FontColor(isDark ? "#94A3B8" : "#64748B");
            });
        }

        private void ComposeFallbackIssuerSigner(IContainer container, string inkColor, string lineColor, bool isDark)
        {
            container.Column(col =>
            {
                col.Spacing(2);
                col.Item().Height(22).AlignBottom()
                    .Text(model.OrganizationName)
                    .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(11)
                    .FontColor(isDark ? "#E5C77B" : "#475569");
                col.Item().LineHorizontal(0.75f).LineColor(lineColor);
                col.Item().PaddingTop(2).Text("Authorized Digital Seal").FontSize(8.5f).Bold().FontColor(inkColor);
                col.Item().Text(model.OrganizationName).FontSize(7.5f).FontColor(isDark ? "#94A3B8" : "#64748B");
            });
        }

        private void ComposeMonogramOrLogo(IContainer container, string bgHex, string textHex)
        {
            if (model.OrganizationLogoBytes is { Length: > 0 })
            {
                container.Background(Colors.White).Padding(3).Image(model.OrganizationLogoBytes).FitArea();
                return;
            }

            container.Background(bgHex).AlignCenter().AlignMiddle()
                .Text(BuildOrgMonogram(model.OrganizationName))
                .FontSize(13).Bold().LetterSpacing(0.06f).FontColor(textHex);
        }

        private void ComposeLightTrustPill(IContainer container, string accent)
        {
            var (label, bg, fg) = model.OrganizationTrustTier switch
            {
                TrustTier.OfficiallyVerified => ("OFFICIALLY VERIFIED", "#EFF6FF", "#1D4ED8"),
                TrustTier.DomainVerified => ("DOMAIN VERIFIED", "#ECFDF5", "#047857"),
                _ => ("DIGITAL CREDENTIAL", "#F8FAFC", accent)
            };

            container.Background(bg).Border(0.75f).BorderColor(fg).PaddingHorizontal(8).PaddingVertical(3)
                .Text(label).FontSize(7f).Bold().LetterSpacing(0.06f).FontColor(fg);
        }

        private void ComposeDarkTrustPill(IContainer container, string accent)
        {
            var label = FormatTrustTierUpper(model.OrganizationTrustTier);
            container.Background("#102924").Border(0.75f).BorderColor(accent).PaddingHorizontal(9).PaddingVertical(3)
                .Text($"●  {label}").FontSize(7f).Bold().LetterSpacing(0.06f).FontColor(accent);
        }

        // ------------------------------------------------------------------
        // FULL-PAGE VECTOR SVG ORNAMENT & SEAL GENERATORS
        // ------------------------------------------------------------------
        private static string BuildPresetBackgroundSvg(string presetTheme, string accentHex, bool isLandscape)
        {
            var w = isLandscape ? 842 : 595;
            var h = isLandscape ? 595 : 842;

            return presetTheme switch
            {
                "royal-prestige" => BuildOrnateFrameSvg(w, h,
                    paper: "#FDFBF7",
                    outerColor: "#0F1D3A",
                    goldColor: ResolveOrDefault(accentHex, "#C6A15B", "#0F172A"),
                    watermarkColor: "#C6A15B"),

                "emerald-accreditation" => BuildOrnateFrameSvg(w, h,
                    paper: "#F7FAF8",
                    outerColor: "#064E3B",
                    goldColor: "#C8A45D",
                    watermarkColor: ResolveOrDefault(accentHex, "#065F46", "#0F172A")),

                "crimson-honor" => BuildOrnateFrameSvg(w, h,
                    paper: "#FCF9F4",
                    outerColor: ResolveOrDefault(accentHex, "#6B1226", "#0F172A"),
                    goldColor: "#C6A15B",
                    watermarkColor: "#7F1D1D"),

                "swiss-editorial" => BuildSwissEditorialSvg(w, h,
                    accent: ResolveOrDefault(accentHex, "#10B981", "#0F172A"),
                    isLandscape: isLandscape),

                "obsidian-platinum" => BuildDarkLuxurySvg(w, h,
                    bg: "#090D16",
                    accent: ResolveOrDefault(accentHex, "#E5C77B", "#0F172A"),
                    isCyber: false),

                "midnight-cyber" => BuildDarkLuxurySvg(w, h,
                    bg: "#070B14",
                    accent: ResolveOrDefault(accentHex, "#38BDF8", "#0F172A"),
                    isCyber: true),

                "official-guilloche" => BuildGuillocheHeaderSvg(w, h,
                    navy: ResolveOrDefault(accentHex, "#0E2A47", "#0F172A"),
                    headerHeight: isLandscape ? 86 : 96),

                "executive-letterhead" => BuildExecutiveLetterheadSvg(w, h,
                    accent: ResolveOrDefault(accentHex, "#1E3A5F", "#0F172A")),

                "arctic-calibration" => BuildArcticCalibrationSvg(w, h,
                    steel: ResolveOrDefault(accentHex, "#0C4A6E", "#0F172A"),
                    headerHeight: isLandscape ? 78 : 88),

                "minimal-atelier" => BuildMinimalAtelierSvg(w, h,
                    ink: ResolveOrDefault(accentHex, "#18181B", "#0F172A")),

                _ => BuildSwissEditorialSvg(w, h, ResolveOrDefault(accentHex, "#10B981", "#0F172A"), isLandscape)
            };
        }

        private static string BuildOrnateFrameSvg(int w, int h, string paper, string outerColor, string goldColor, string watermarkColor)
        {
            var cx = w / 2;
            var cy = h / 2;
            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="{paper}" />
                  <!-- Subtle central geometric rosette watermark -->
                  <g opacity="0.06" stroke="{watermarkColor}" fill="none" stroke-width="1">
                    <circle cx="{cx}" cy="{cy}" r="148" />
                    <circle cx="{cx}" cy="{cy}" r="126" stroke-dasharray="4 4" />
                    <circle cx="{cx}" cy="{cy}" r="94" />
                    <polygon points="{cx},{cy - 138} {cx + 120},{cy + 69} {cx - 120},{cy + 69}" />
                    <polygon points="{cx},{cy + 138} {cx + 120},{cy - 69} {cx - 120},{cy - 69}" />
                  </g>
                  <!-- Outer triple luxury frame -->
                  <rect x="18" y="18" width="{w - 36}" height="{h - 36}" fill="none" stroke="{goldColor}" stroke-width="2.2" />
                  <rect x="24" y="24" width="{w - 48}" height="{h - 48}" fill="none" stroke="{outerColor}" stroke-width="1.2" />
                  <rect x="30" y="30" width="{w - 60}" height="{h - 60}" fill="none" stroke="{goldColor}" stroke-width="0.7" opacity="0.75" />
                  <!-- Corner golden L-brackets & diamond accents -->
                  <path d="M 18 52 L 18 18 L 52 18" fill="none" stroke="{goldColor}" stroke-width="4.2" />
                  <path d="M {w - 52} 18 L {w - 18} 18 L {w - 18} 52" fill="none" stroke="{goldColor}" stroke-width="4.2" />
                  <path d="M 18 {h - 52} L 18 {h - 18} L 52 {h - 18}" fill="none" stroke="{goldColor}" stroke-width="4.2" />
                  <path d="M {w - 52} {h - 18} L {w - 18} {h - 18} L {w - 18} {h - 52}" fill="none" stroke="{goldColor}" stroke-width="4.2" />
                  <polygon points="36,30 42,36 36,42 30,36" fill="{goldColor}" />
                  <polygon points="{w - 36},30 {w - 30},36 {w - 36},42 {w - 42},36" fill="{goldColor}" />
                  <polygon points="36,{h - 42} 42,{h - 36} 36,{h - 30} 30,{h - 36}" fill="{goldColor}" />
                  <polygon points="{w - 36},{h - 42} {w - 30},{h - 36} {w - 36},{h - 30} {w - 42},{h - 36}" fill="{goldColor}" />
                </svg>
                """;
        }

        private static string BuildSwissEditorialSvg(int w, int h, string accent, bool isLandscape)
        {
            if (!isLandscape)
            {
                return $"""
                    <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                      <rect x="0" y="0" width="{w}" height="{h}" fill="#FFFFFF" />
                      <rect x="0" y="0" width="{w}" height="6" fill="{accent}" />
                      <line x1="20" y1="{h - 20}" x2="{w - 20}" y2="{h - 20}" stroke="#E2E8F0" stroke-width="1" />
                    </svg>
                    """;
            }

            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="#FFFFFF" />
                  <!-- Left architectural obsidian spine -->
                  <rect x="0" y="0" width="218" height="{h}" fill="#0B1220" />
                  <!-- Subtle grid watermark in spine -->
                  <g opacity="0.07" stroke="#94A3B8" stroke-width="0.6">
                    <line x1="24" y1="0" x2="24" y2="{h}" />
                    <line x1="194" y1="0" x2="194" y2="{h}" />
                    <circle cx="218" cy="120" r="95" fill="none" />
                  </g>
                  <!-- Crisp accent stripe separating spine & canvas + top accent bar -->
                  <rect x="218" y="0" width="4" height="{h}" fill="{accent}" />
                  <rect x="222" y="0" width="{w - 222}" height="5" fill="{accent}" opacity="0.85" />
                  <!-- Subtle right-corner architectural marks -->
                  <circle cx="{w - 48}" cy="74" r="96" fill="none" stroke="#E2E8F0" stroke-width="0.8" opacity="0.7" />
                </svg>
                """;
        }

        private static string BuildDarkLuxurySvg(int w, int h, string bg, string accent, bool isCyber)
        {
            var sb = new StringBuilder();
            sb.Append($"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="{bg}" />
                  <!-- Atmospheric radial rings -->
                  <circle cx="{w - 130}" cy="110" r="190" fill="{accent}" opacity="0.06" />
                  <circle cx="110" cy="{h - 90}" r="160" fill="{accent}" opacity="0.04" />
                  <!-- Crisp metallic hairline frame -->
                  <rect x="20" y="20" width="{w - 40}" height="{h - 40}" fill="none" stroke="{accent}" stroke-width="1.2" opacity="0.85" />
                  <rect x="26" y="26" width="{w - 52}" height="{h - 52}" fill="none" stroke="#334155" stroke-width="0.6" />
                """);

            if (isCyber)
            {
                sb.Append($"""
                  <!-- Geometric cyber corner traces -->
                  <path d="M 20 72 L 20 20 L 72 20" fill="none" stroke="{accent}" stroke-width="2.5" />
                  <path d="M {w - 72} 20 L {w - 20} 20 L {w - 20} 72" fill="none" stroke="{accent}" stroke-width="2.5" />
                  <path d="M 20 {h - 72} L 20 {h - 20} L 72 {h - 20}" fill="none" stroke="{accent}" stroke-width="2.5" />
                  <path d="M {w - 72} {h - 20} L {w - 20} {h - 20} L {w - 20} {h - 72}" fill="none" stroke="{accent}" stroke-width="2.5" />
                  <path d="M {w - 180} 26 L {w - 150} 52 L {w - 46} 52" fill="none" stroke="{accent}" stroke-width="0.9" opacity="0.45" />
                  <circle cx="{w - 180}" cy="26" r="2.5" fill="{accent}" />
                  <circle cx="{w - 46}" cy="52" r="2.5" fill="{accent}" />
                """);
            }
            else
            {
                sb.Append($"""
                  <!-- Subtle champagne corner accents -->
                  <polygon points="20,20 34,20 20,34" fill="{accent}" opacity="0.8" />
                  <polygon points="{w - 20},20 {w - 34},20 {w - 20},34" fill="{accent}" opacity="0.8" />
                  <polygon points="20,{h - 20} 34,{h - 20} 20,{h - 34}" fill="{accent}" opacity="0.8" />
                  <polygon points="{w - 20},{h - 20} {w - 34},{h - 20} {w - 20},{h - 34}" fill="{accent}" opacity="0.8" />
                """);
            }

            sb.Append("</svg>");
            return sb.ToString();
        }

        private static string BuildGuillocheHeaderSvg(int w, int h, string navy, int headerHeight)
        {
            var bandTop = 20;
            var bandWidth = w - 40;
            var waves = new StringBuilder();
            for (var i = 0; i < 6; i++)
            {
                var yBase = bandTop + 14 + (i * 11);
                var amp = 10 + (i % 3) * 4;
                waves.Append($"<path d=\"M 20 {yBase} Q {w / 4} {yBase - amp} {w / 2} {yBase} T {w - 20} {yBase}\" fill=\"none\" stroke=\"#FFFFFF\" stroke-width=\"0.7\" opacity=\"0.16\" />");
            }

            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="#FFFFFF" />
                  <rect x="20" y="{bandTop}" width="{bandWidth}" height="{headerHeight}" fill="{navy}" />
                  {waves}
                  <rect x="20" y="{bandTop + headerHeight}" width="{bandWidth}" height="3" fill="#C6A15B" />
                  <rect x="20" y="20" width="{bandWidth}" height="{h - 40}" fill="none" stroke="{navy}" stroke-width="1.5" />
                  <rect x="24" y="24" width="{bandWidth - 8}" height="{h - 48}" fill="none" stroke="#CBD5E1" stroke-width="0.6" />
                </svg>
                """;
        }

        private static string BuildExecutiveLetterheadSvg(int w, int h, string accent)
        {
            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="#FFFFFF" />
                  <rect x="0" y="0" width="{w}" height="10" fill="{accent}" />
                  <rect x="0" y="10" width="{w}" height="2.5" fill="#C6A15B" />
                  <rect x="18" y="22" width="{w - 36}" height="{h - 40}" fill="none" stroke="#CBD5E1" stroke-width="0.8" />
                  <circle cx="{w - 76}" cy="{h - 140}" r="110" fill="none" stroke="{accent}" stroke-width="0.8" opacity="0.06" />
                  <circle cx="{w - 76}" cy="{h - 140}" r="84" fill="none" stroke="{accent}" stroke-width="0.6" opacity="0.06" />
                </svg>
                """;
        }

        private static string BuildArcticCalibrationSvg(int w, int h, string steel, int headerHeight)
        {
            var bandWidth = w - 40;
            var gridLines = new StringBuilder();
            for (var x = 40; x < w - 20; x += 28)
            {
                gridLines.Append($"<line x1=\"{x}\" y1=\"20\" x2=\"{x}\" y2=\"{20 + headerHeight}\" stroke=\"#38BDF8\" stroke-width=\"0.4\" opacity=\"0.22\" />");
            }
            for (var y = 36; y < 20 + headerHeight; y += 20)
            {
                gridLines.Append($"<line x1=\"20\" y1=\"{y}\" x2=\"{w - 20}\" y2=\"{y}\" stroke=\"#38BDF8\" stroke-width=\"0.4\" opacity=\"0.22\" />");
            }

            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="#FFFFFF" />
                  <rect x="20" y="20" width="{bandWidth}" height="{headerHeight}" fill="{steel}" />
                  {gridLines}
                  <rect x="20" y="{20 + headerHeight}" width="{bandWidth}" height="3" fill="#0284C7" />
                  <rect x="20" y="20" width="{bandWidth}" height="{h - 40}" fill="none" stroke="{steel}" stroke-width="1.2" />
                </svg>
                """;
        }

        private static string BuildMinimalAtelierSvg(int w, int h, string ink)
        {
            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">
                  <rect x="0" y="0" width="{w}" height="{h}" fill="#FAF8F5" />
                  <rect x="24" y="24" width="{w - 48}" height="{h - 48}" fill="none" stroke="{ink}" stroke-width="0.9" opacity="0.85" />
                  <!-- Minimalist architectural corner ticks -->
                  <line x1="16" y1="24" x2="24" y2="24" stroke="{ink}" stroke-width="0.9" />
                  <line x1="24" y1="16" x2="24" y2="24" stroke="{ink}" stroke-width="0.9" />
                  <line x1="{w - 24}" y1="24" x2="{w - 16}" y2="24" stroke="{ink}" stroke-width="0.9" />
                  <line x1="{w - 24}" y1="16" x2="{w - 24}" y2="24" stroke="{ink}" stroke-width="0.9" />
                  <line x1="16" y1="{h - 24}" x2="24" y2="{h - 24}" stroke="{ink}" stroke-width="0.9" />
                  <line x1="24" y1="{h - 24}" x2="24" y2="{h - 16}" stroke="{ink}" stroke-width="0.9" />
                  <line x1="{w - 24}" y1="{h - 24}" x2="{w - 16}" y2="{h - 24}" stroke="{ink}" stroke-width="0.9" />
                  <line x1="{w - 24}" y1="{h - 24}" x2="{w - 24}" y2="{h - 16}" stroke="{ink}" stroke-width="0.9" />
                </svg>
                """;
        }

        private static string BuildScallopedSealSvg(string primaryColor, string coreColor)
        {
            // 16-point precision star-scallop embossed vector seal
            var points = new StringBuilder();
            const int spikes = 16;
            const double cx = 50;
            const double cy = 50;
            const double outerR = 46;
            const double innerR = 39;

            for (var i = 0; i < spikes * 2; i++)
            {
                var r = i % 2 == 0 ? outerR : innerR;
                var angle = (Math.PI * i) / spikes;
                var x = cx + r * Math.Cos(angle);
                var y = cy + r * Math.Sin(angle);
                points.Append(FormattableString.Invariant($"{x:F1},{y:F1} "));
            }

            return $"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">
                  <polygon points="{points.ToString().TrimEnd()}" fill="{primaryColor}" />
                  <circle cx="50" cy="50" r="32" fill="{coreColor}" stroke="#FFFFFF" stroke-width="1.5" opacity="0.95" />
                  <circle cx="50" cy="50" r="27" fill="none" stroke="{primaryColor}" stroke-width="1.2" stroke-dasharray="2.5 2.5" />
                  <path d="M 38 51 L 46 59 L 63 42" fill="none" stroke="{primaryColor}" stroke-width="4.2" stroke-linecap="round" stroke-linejoin="round" />
                </svg>
                """;
        }

        // ------------------------------------------------------------------
        // PARSING & DATA HELPERS
        // ------------------------------------------------------------------
        private List<(string Label, string Value)> BuildKeyMetricCells(
            IReadOnlyList<(string Key, string Value)> metadata,
            int maxCount)
        {
            var result = new List<(string Label, string Value)>();
            foreach (var (k, v) in metadata.Take(Math.Max(0, maxCount - 1)))
            {
                result.Add((HumanizeKey(k), v));
            }

            if (result.Count < maxCount)
            {
                result.Add(("Issued Date", model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)));
            }

            if (result.Count < maxCount && model.ExpiresAtUtc.HasValue)
            {
                result.Add(("Valid Until", model.ExpiresAtUtc.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)));
            }

            if (result.Count < maxCount)
            {
                result.Add(("Credential Code", model.DocumentCode));
            }

            return result;
        }

        private string ShortFingerprintLine()
        {
            if (string.IsNullOrWhiteSpace(model.PayloadSha256))
            {
                return "Ed25519 • Verified";
            }

            var shortHash = model.PayloadSha256.Length > 14
                ? model.PayloadSha256[..14]
                : model.PayloadSha256;
            return $"SHA256: {shortHash}…";
        }

        private string BuildDateLine()
        {
            var issued = model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
            return model.ExpiresAtUtc.HasValue
                ? $"Issued: {issued}  •  Valid Until: {model.ExpiresAtUtc.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}"
                : $"Issued: {issued}";
        }

        private static string BuildOrgMonogram(string orgName)
        {
            if (string.IsNullOrWhiteSpace(orgName))
            {
                return "BQ";
            }

            var parts = orgName
                .Split([' ', '-', '&', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => char.IsLetterOrDigit(p[0]))
                .ToArray();

            if (parts.Length >= 2)
            {
                return string.Create(2, parts, (span, p) =>
                {
                    span[0] = char.ToUpperInvariant(p[0][0]);
                    span[1] = char.ToUpperInvariant(p[1][0]);
                });
            }

            return orgName.Length >= 2
                ? orgName[..2].ToUpperInvariant()
                : orgName.ToUpperInvariant();
        }

        private static string FormatTrustTierUpper(TrustTier tier) => tier switch
        {
            TrustTier.OfficiallyVerified => "OFFICIALLY VERIFIED",
            TrustTier.DomainVerified => "DOMAIN VERIFIED",
            _ => "VERIFIED CREDENTIAL"
        };

        private static string ResolveOrDefault(string? candidate, string presetDefault, string ignoreNeutral)
        {
            if (string.IsNullOrWhiteSpace(candidate) ||
                string.Equals(candidate, ignoreNeutral, StringComparison.OrdinalIgnoreCase))
            {
                return presetDefault;
            }

            return candidate;
        }

        private Dictionary<string, string> BuildTokenDictionary(IReadOnlyList<(string Key, string Value)> metadata)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["{{RecipientName}}"] = model.RecipientName,
                ["{{Title}}"] = model.Title,
                ["{{Category}}"] = FormatCategoryLabel(model.Category),
                ["{{IssueDate}}"] = model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                ["{{ExpiryDate}}"] = model.ExpiresAtUtc?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "No Expiration",
                ["{{DocumentCode}}"] = model.DocumentCode,
                ["{{OrganizationName}}"] = model.OrganizationName
            };

            foreach (var (k, v) in metadata)
            {
                map[$"{{{{{k}}}}}"] = v;
            }

            return map;
        }

        private static string ResolveTokenText(string token, Dictionary<string, string> tokenMap)
        {
            if (tokenMap.TryGetValue(token.Trim(), out var exact))
            {
                return exact;
            }

            var result = token;
            foreach (var kvp in tokenMap)
            {
                result = result.Replace(kvp.Key, kvp.Value, StringComparison.OrdinalIgnoreCase);
            }

            return result;
        }

        private static IReadOnlyList<(string Key, string Value)> ParseMetadataPairs(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return [];
                }

                var list = new List<(string, string)>();
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    var val = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString()
                        : prop.Value.ToString();

                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        list.Add((prop.Name, val));
                    }
                }

                return list;
            }
            catch
            {
                return [];
            }
        }

        private static IReadOnlyList<OverlayFieldConfig> ParseOverlayFields(string? layoutConfigJson)
        {
            if (string.IsNullOrWhiteSpace(layoutConfigJson))
            {
                return [];
            }

            try
            {
                using var doc = JsonDocument.Parse(layoutConfigJson);
                if (!doc.RootElement.TryGetProperty("fields", out var fieldsElem) ||
                    fieldsElem.ValueKind != JsonValueKind.Array)
                {
                    return [];
                }

                var result = new List<OverlayFieldConfig>();
                foreach (var item in fieldsElem.EnumerateArray())
                {
                    var token = item.TryGetProperty("token", out var t) ? t.GetString() : null;
                    if (string.IsNullOrWhiteSpace(token))
                    {
                        continue;
                    }

                    result.Add(new OverlayFieldConfig(
                        Token: token,
                        XPercent: item.TryGetProperty("x", out var x) && x.TryGetDouble(out var xv) ? xv : 10,
                        YPercent: item.TryGetProperty("y", out var y) && y.TryGetDouble(out var yv) ? yv : 10,
                        WidthPercent: item.TryGetProperty("width", out var w) && w.TryGetDouble(out var wv) ? wv : 30,
                        FontSize: item.TryGetProperty("fontSize", out var fs) && fs.TryGetSingle(out var fsv) ? fsv : 14f,
                        FontWeight: item.TryGetProperty("fontWeight", out var fw) ? fw.GetString() : "normal",
                        Color: item.TryGetProperty("color", out var c) ? c.GetString() : "#0F172A",
                        TextAlign: item.TryGetProperty("textAlign", out var ta) ? ta.GetString() : "left"));
                }

                return result;
            }
            catch
            {
                return [];
            }
        }

        private static string SanitizeHexColor(string? candidate, string fallback)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return fallback;
            }

            var trimmed = candidate.Trim();
            if (trimmed.Length == 7 && trimmed[0] == '#' &&
                trimmed[1..].All(Uri.IsHexDigit))
            {
                return trimmed;
            }

            return fallback;
        }

        private static string FormatCategoryLabel(DocumentCategory category) => category switch
        {
            DocumentCategory.Certificate => "Certificate",
            DocumentCategory.HrDocument => "HR & Compliance Document",
            DocumentCategory.Authorization => "Official Authorization",
            DocumentCategory.WarrantyService => "Calibration & Service Certificate",
            _ => category.ToString()
        };

        private static string HumanizeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return string.Empty;
            }

            var chars = new List<char>(key.Length + 6);
            for (var i = 0; i < key.Length; i++)
            {
                var ch = key[i];
                if (i == 0)
                {
                    chars.Add(char.ToUpperInvariant(ch));
                }
                else if (ch is '_' or '-')
                {
                    chars.Add(' ');
                }
                else if (char.IsUpper(ch) && i > 0 && !char.IsUpper(key[i - 1]))
                {
                    chars.Add(' ');
                    chars.Add(ch);
                }
                else
                {
                    chars.Add(ch);
                }
            }

            return new string(chars.ToArray());
        }

        private static ParsedLayoutOptions ParseLayoutOptions(
            string? layoutConfigJson,
            TemplateBaseStyle baseStyle,
            string? orgPrimaryColor)
        {
            var fallbackPreset = baseStyle switch
            {
                TemplateBaseStyle.ClassicAcademic => "royal-prestige",
                TemplateBaseStyle.CorporateAuth => "official-guilloche",
                TemplateBaseStyle.HrLetterhead => "executive-letterhead",
                _ => "swiss-editorial"
            };

            var accent = SanitizeHexColor(orgPrimaryColor, "#0F172A");
            if (string.IsNullOrWhiteSpace(layoutConfigJson))
            {
                return new ParsedLayoutOptions(fallbackPreset, accent, false, null);
            }

            try
            {
                using var doc = JsonDocument.Parse(layoutConfigJson);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return new ParsedLayoutOptions(fallbackPreset, accent, false, null);
                }

                var preset = fallbackPreset;
                if (root.TryGetProperty("presetTheme", out var pt) && pt.ValueKind == JsonValueKind.String)
                {
                    var raw = pt.GetString()?.Trim().ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(raw) && SupportedPresetThemes.Contains(raw))
                    {
                        preset = raw;
                    }
                }

                if (root.TryGetProperty("accentColor", out var ac) && ac.ValueKind == JsonValueKind.String)
                {
                    accent = SanitizeHexColor(ac.GetString(), accent);
                }

                var bilingual = root.TryGetProperty("bilingual", out var b) && b.ValueKind == JsonValueKind.True;
                var secondaryTitle = root.TryGetProperty("secondaryTitle", out var st) && st.ValueKind == JsonValueKind.String
                    ? st.GetString()
                    : null;

                return new ParsedLayoutOptions(preset, accent, bilingual, secondaryTitle);
            }
            catch
            {
                return new ParsedLayoutOptions(fallbackPreset, accent, false, null);
            }
        }

        private sealed record ParsedLayoutOptions(
            string PresetTheme,
            string AccentColor,
            bool Bilingual,
            string? SecondaryTitle);

        private sealed record OverlayFieldConfig(
            string Token,
            double XPercent,
            double YPercent,
            double WidthPercent,
            float FontSize,
            string? FontWeight,
            string? Color,
            string? TextAlign);
    }
}
