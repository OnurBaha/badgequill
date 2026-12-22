using System.Globalization;
using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Domain.Enums;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BadgeQuill.Infrastructure.Rendering;

/// <summary>
/// Deterministic PDF and high-resolution PNG credential renderer backed by QuestPDF (Community)
/// and QRCoder (PngByteQRCode with strict `using` disposal).
/// Renders 4 built-in institutional styles plus CustomUpload percentage-based coordinate overlays
/// from a single IDocument implementation (zero duplicate layout logic).
/// </summary>
public sealed class QuestPdfDocumentRenderer : IDocumentRenderer
{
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
            var pageSize = model.Orientation == TemplateOrientation.Landscape
                ? PageSizes.A4.Landscape()
                : PageSizes.A4;

            var accentHex = SanitizeHexColor(model.OrganizationPrimaryColor, "#0F172A");
            var metadata = ParseMetadataPairs(model.MetadataJson);

            container.Page(page =>
            {
                page.Size(pageSize);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily(Fonts.Arial).FontColor("#0F172A").FontSize(10));

                if (model.BaseStyle == TemplateBaseStyle.CustomUpload && model.BackgroundImageBytes is { Length: > 0 })
                {
                    page.Margin(0);
                    page.Background().Image(model.BackgroundImageBytes).FitArea();
                    page.Content().Element(c => ComposeCustomOverlay(c, pageSize, accentHex, metadata));
                }
                else
                {
                    page.Margin(24);
                    page.Content().Element(c =>
                    {
                        switch (model.BaseStyle)
                        {
                            case TemplateBaseStyle.ClassicAcademic:
                                ComposeClassicAcademic(c, accentHex, metadata);
                                break;
                            case TemplateBaseStyle.CorporateAuth:
                                ComposeCorporateAuth(c, accentHex, metadata);
                                break;
                            case TemplateBaseStyle.HrLetterhead:
                                ComposeHrLetterhead(c, accentHex, metadata);
                                break;
                            default:
                                ComposeModernMinimal(c, accentHex, metadata);
                                break;
                        }
                    });
                }

                if (!string.IsNullOrWhiteSpace(model.WatermarkText))
                {
                    page.Foreground().AlignCenter().AlignMiddle().Rotate(-30)
                        .Text(model.WatermarkText.ToUpperInvariant())
                        .FontSize(64)
                        .Bold()
                        .FontColor("#28B91C1C");
                }
            });
        }

        private void ComposeModernMinimal(IContainer container, string accentHex, IReadOnlyList<(string Key, string Value)> metadata)
        {
            var bilingual = ParseBilingualConfig(model.LayoutConfigJson);
            container.Border(1).BorderColor("#E2E8F0").Row(row =>
            {
                row.ConstantItem(8).Background(accentHex);

                row.RelativeItem().Padding(28).Column(col =>
                {
                    col.Spacing(14);

                    // Top bar: Org identity + Verified tier tag
                    col.Item().Row(header =>
                    {
                        if (model.OrganizationLogoBytes is { Length: > 0 })
                        {
                            header.ConstantItem(48).Height(48).Image(model.OrganizationLogoBytes).FitArea();
                            header.ConstantItem(12);
                        }

                        header.RelativeItem().Column(orgCol =>
                        {
                            orgCol.Item().Text(model.OrganizationName).FontSize(14).Bold().FontColor("#0F172A");
                            if (!string.IsNullOrWhiteSpace(model.VerifiedDomain))
                            {
                                orgCol.Item().Text(model.VerifiedDomain).FontSize(9).FontColor("#475569");
                            }
                        });

                        header.AutoItem().AlignRight().Element(b => ComposeTrustPill(b, accentHex));
                    });

                    col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");

                    // Credential title & recipient
                    col.Item().PaddingTop(8).Text(FormatCategoryLabel(model.Category).ToUpperInvariant())
                        .FontSize(9).Bold().LetterSpacing(0.08f).FontColor(accentHex);

                    col.Item().Text(model.Title).FontSize(22).Bold().FontColor("#0F172A");

                    if (bilingual.Enabled && !string.IsNullOrWhiteSpace(bilingual.SecondaryTitle))
                    {
                        col.Item().Text(bilingual.SecondaryTitle).FontSize(13).Italic().FontColor("#475569");
                    }

                    col.Item().PaddingTop(6).Text(bilingual.Enabled ? "Issued to / Verilen Kişi" : "Issued to")
                        .FontSize(9).FontColor("#64748B");
                    col.Item().Text(model.RecipientName).FontSize(26).Bold().FontColor("#0F172A");

                    // Metadata strip
                    if (metadata.Count > 0)
                    {
                        col.Item().PaddingTop(8).Element(m => ComposeMetadataGrid(m, metadata));
                    }

                    // Dates row
                    col.Item().PaddingTop(6).Row(dates =>
                    {
                        dates.Spacing(28);
                        dates.AutoItem().Column(d =>
                        {
                            d.Item().Text(bilingual.Enabled ? "ISSUED DATE / DÜZENLEME" : "ISSUED DATE").FontSize(8).Bold().FontColor("#64748B");
                            d.Item().Text(model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)).FontSize(10).SemiBold();
                        });

                        if (model.ExpiresAtUtc.HasValue)
                        {
                            dates.AutoItem().Column(d =>
                            {
                                d.Item().Text(bilingual.Enabled ? "VALID UNTIL / GEÇERLİLİK" : "VALID UNTIL").FontSize(8).Bold().FontColor("#64748B");
                                d.Item().Text(model.ExpiresAtUtc.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)).FontSize(10).SemiBold();
                            });
                        }

                        dates.AutoItem().Column(d =>
                        {
                            d.Item().Text(bilingual.Enabled ? "CREDENTIAL CODE / BELGE KODU" : "CREDENTIAL CODE").FontSize(8).Bold().FontColor("#64748B");
                            d.Item().Text(model.DocumentCode).FontSize(10).Bold().FontColor(accentHex);
                        });
                    });

                    col.Item().ExtendVertical();

                    // Footer: Signers + QR Verification Block
                    col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");
                    col.Item().PaddingTop(8).Element(ComposeVerificationFooter);
                });
            });
        }

        private void ComposeClassicAcademic(IContainer container, string accentHex, IReadOnlyList<(string Key, string Value)> metadata)
        {
            var bilingual = ParseBilingualConfig(model.LayoutConfigJson);
            container.Border(2).BorderColor(accentHex).Padding(5)
                .Border(0.75f).BorderColor("#CBD5E1").Padding(24).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().AlignCenter().Column(head =>
                    {
                        head.Spacing(4);
                        if (model.OrganizationLogoBytes is { Length: > 0 })
                        {
                            head.Item().AlignCenter().Height(44).Image(model.OrganizationLogoBytes).FitHeight();
                        }

                        head.Item().AlignCenter().Text(model.OrganizationName.ToUpperInvariant())
                            .FontSize(13).Bold().LetterSpacing(0.1f).FontColor(accentHex);

                        if (!string.IsNullOrWhiteSpace(model.OrganizationLegalName))
                        {
                            head.Item().AlignCenter().Text(model.OrganizationLegalName).FontSize(9).FontColor("#64748B");
                        }
                    });

                    col.Item().PaddingVertical(4).LineHorizontal(1).LineColor(accentHex);

                    col.Item().AlignCenter().PaddingTop(8).Text(FormatCategoryLabel(model.Category).ToUpperInvariant())
                        .FontSize(10).LetterSpacing(0.12f).FontColor("#475569");

                    col.Item().AlignCenter().Text(model.Title)
                        .FontFamily(Fonts.TimesNewRoman).FontSize(24).Bold().FontColor("#0F172A");

                    if (bilingual.Enabled && !string.IsNullOrWhiteSpace(bilingual.SecondaryTitle))
                    {
                        col.Item().AlignCenter().Text(bilingual.SecondaryTitle)
                            .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(13).FontColor("#475569");
                    }

                    col.Item().AlignCenter().PaddingTop(6)
                        .Text(bilingual.Enabled ? "This certifies that / Bu belge aşağıda adı geçen kişinin" : "This certifies that")
                        .FontFamily(Fonts.TimesNewRoman).Italic().FontSize(11).FontColor("#475569");

                    col.Item().AlignCenter().Text(model.RecipientName)
                        .FontFamily(Fonts.TimesNewRoman).FontSize(28).Bold().FontColor(accentHex);

                    if (metadata.Count > 0)
                    {
                        col.Item().AlignCenter().PaddingTop(6).Element(m => ComposeMetadataGrid(m, metadata));
                    }

                    col.Item().AlignCenter().PaddingTop(4).Text(BuildDateLine())
                        .FontSize(9.5f).FontColor("#475569");

                    col.Item().ExtendVertical();
                    col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");
                    col.Item().PaddingTop(8).Element(ComposeVerificationFooter);
                });
        }

        private void ComposeCorporateAuth(IContainer container, string accentHex, IReadOnlyList<(string Key, string Value)> metadata)
        {
            var bilingual = ParseBilingualConfig(model.LayoutConfigJson);
            container.Border(1.5f).BorderColor(accentHex).Column(outer =>
            {
                // Top institutional banner
                outer.Item().Background(accentHex).PaddingHorizontal(24).PaddingVertical(16).Row(header =>
                {
                    if (model.OrganizationLogoBytes is { Length: > 0 })
                    {
                        header.ConstantItem(44).Height(44).Image(model.OrganizationLogoBytes).FitArea();
                        header.ConstantItem(12);
                    }

                    header.RelativeItem().Column(c =>
                    {
                        c.Item().Text(model.OrganizationName).FontSize(15).Bold().FontColor(Colors.White);
                        c.Item().Text(model.OrganizationLegalName ?? model.VerifiedDomain ?? "Official Authorization Record")
                            .FontSize(9).FontColor("#E2E8F0");
                    });

                    header.AutoItem().AlignMiddle().Background("#FFFFFF").PaddingHorizontal(10).PaddingVertical(4)
                        .Text(model.DocumentCode).FontSize(10).Bold().FontColor(accentHex);
                });

                outer.Item().Padding(24).Column(col =>
                {
                    col.Spacing(12);

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text(bilingual.Enabled
                                    ? "OFFICIAL AUTHORIZATION / RESMİ YETKİ BELGESİ"
                                    : "OFFICIAL AUTHORIZATION / ACCREDITATION")
                                .FontSize(9).Bold().FontColor(accentHex);
                            c.Item().Text(model.Title).FontSize(20).Bold().FontColor("#0F172A");
                            if (bilingual.Enabled && !string.IsNullOrWhiteSpace(bilingual.SecondaryTitle))
                            {
                                c.Item().Text(bilingual.SecondaryTitle).FontSize(11).Italic().FontColor("#475569");
                            }
                        });
                        r.AutoItem().Element(b => ComposeTrustPill(b, accentHex));
                    });

                    col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#E2E8F0").Padding(14).Column(box =>
                    {
                        box.Spacing(4);
                        box.Item().Text("AUTHORIZED ENTITY / RECIPIENT").FontSize(8).Bold().FontColor("#64748B");
                        box.Item().Text(model.RecipientName).FontSize(20).Bold().FontColor("#0F172A");
                        box.Item().Text(BuildDateLine()).FontSize(9.5f).FontColor("#334155");
                    });

                    if (metadata.Count > 0)
                    {
                        col.Item().Element(m => ComposeMetadataGrid(m, metadata));
                    }

                    col.Item().ExtendVertical();
                    col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");
                    col.Item().PaddingTop(8).Element(ComposeVerificationFooter);
                });
            });
        }

        private void ComposeHrLetterhead(IContainer container, string accentHex, IReadOnlyList<(string Key, string Value)> metadata)
        {
            var bilingual = ParseBilingualConfig(model.LayoutConfigJson);
            container.Border(0.75f).BorderColor("#CBD5E1").Padding(28).Column(col =>
            {
                col.Spacing(14);

                // Formal letterhead top
                col.Item().Row(head =>
                {
                    if (model.OrganizationLogoBytes is { Length: > 0 })
                    {
                        head.ConstantItem(52).Height(52).Image(model.OrganizationLogoBytes).FitArea();
                        head.ConstantItem(14);
                    }

                    head.RelativeItem().Column(c =>
                    {
                        c.Item().Text(model.OrganizationName).FontSize(15).Bold().FontColor(accentHex);
                        if (!string.IsNullOrWhiteSpace(model.OrganizationLegalName))
                        {
                            c.Item().Text(model.OrganizationLegalName).FontSize(9).FontColor("#475569");
                        }

                        if (!string.IsNullOrWhiteSpace(model.VerifiedDomain))
                        {
                            c.Item().Text(model.VerifiedDomain).FontSize(9).FontColor("#64748B");
                        }
                    });

                    head.AutoItem().AlignRight().Column(r =>
                    {
                        r.Item().AlignRight().Element(b => ComposeTrustPill(b, accentHex));
                        r.Item().PaddingTop(4).AlignRight().Text($"Code: {model.DocumentCode}").FontSize(9).Bold();
                    });
                });

                col.Item().LineHorizontal(1.5f).LineColor(accentHex);

                col.Item().PaddingTop(8).Text(model.Title).FontSize(18).Bold().FontColor("#0F172A");
                if (bilingual.Enabled && !string.IsNullOrWhiteSpace(bilingual.SecondaryTitle))
                {
                    col.Item().Text(bilingual.SecondaryTitle).FontSize(12).Italic().FontColor("#475569");
                }

                col.Item().Text(bilingual.Enabled
                        ? $"This official document confirms that {model.RecipientName} has fulfilled all requirements associated with \"{model.Title}\" ({model.OrganizationName}). / İşbu resmi belge, {model.RecipientName} adına \"{model.Title}\" gerekliliklerinin tamamlandığını teyit eder."
                        : $"This official document confirms that {model.RecipientName} has fulfilled all requirements associated with \"{model.Title}\" as recorded by {model.OrganizationName}.")
                    .FontSize(11).LineHeight(1.45f).FontColor("#1E293B");

                // Formal detail table
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(1);
                        cols.RelativeColumn(2);
                    });

                    AddTableRow(table, "Recipient", model.RecipientName);
                    AddTableRow(table, "Category", FormatCategoryLabel(model.Category));
                    AddTableRow(table, "Issued Date (UTC)", model.IssuedAtUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

                    if (model.ExpiresAtUtc.HasValue)
                    {
                        AddTableRow(table, "Valid Until (UTC)", model.ExpiresAtUtc.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    }

                    foreach (var (k, v) in metadata.Take(8))
                    {
                        AddTableRow(table, HumanizeKey(k), v);
                    }
                });

                col.Item().ExtendVertical();
                col.Item().LineHorizontal(0.75f).LineColor("#E2E8F0");
                col.Item().PaddingTop(8).Element(ComposeVerificationFooter);
            });
        }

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
                // Primary layer fills page cleanly
                layers.PrimaryLayer().Width(pageSize.Width).Height(pageSize.Height);

                if (fields.Count == 0)
                {
                    // Fallback clean overlay if custom upload has no fields positioned yet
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

        private void ComposeVerificationFooter(IContainer container)
        {
            container.Row(footer =>
            {
                // Signers column(s)
                footer.RelativeItem(2).Row(signers =>
                {
                    signers.Spacing(24);
                    if (model.PrimarySigner is not null)
                    {
                        signers.RelativeItem().Element(s => ComposeSignerBlock(s, model.PrimarySigner));
                    }

                    if (model.SecondarySigner is not null)
                    {
                        signers.RelativeItem().Element(s => ComposeSignerBlock(s, model.SecondarySigner));
                    }
                });

                // QR + Cryptographic Fingerprint verification block
                footer.RelativeItem(1).AlignRight().Row(qrRow =>
                {
                    qrRow.Spacing(8);
                    qrRow.RelativeItem().AlignRight().AlignMiddle().Column(info =>
                    {
                        info.Item().AlignRight().Text("SCAN TO VERIFY LIVE").FontSize(7.5f).Bold().FontColor("#334155");
                        info.Item().AlignRight().Text(model.DocumentCode).FontSize(8.5f).Bold().FontColor("#0F172A");
                        if (!string.IsNullOrWhiteSpace(model.PayloadSha256))
                        {
                            var shortHash = model.PayloadSha256.Length > 16
                                ? model.PayloadSha256[..16]
                                : model.PayloadSha256;
                            info.Item().AlignRight().Text($"SHA256: {shortHash}…").FontSize(7).FontColor("#64748B");
                        }

                        info.Item().AlignRight().Text(model.BrandName).FontSize(7).FontColor("#94A3B8");
                    });

                    qrRow.ConstantItem(62).Height(62).Border(0.5f).BorderColor("#E2E8F0").Padding(2).Image(qrBytes).FitArea();
                });
            });
        }

        private static void ComposeSignerBlock(IContainer container, SignerRenderSnapshot signer)
        {
            container.Column(col =>
            {
                col.Spacing(3);
                if (signer.SignatureImageBytes is { Length: > 0 })
                {
                    col.Item().Height(32).Image(signer.SignatureImageBytes).FitHeight();
                }
                else
                {
                    col.Item().Height(22);
                }

                col.Item().LineHorizontal(0.75f).LineColor("#94A3B8");
                col.Item().Text(signer.FullName).FontSize(9.5f).Bold().FontColor("#0F172A");
                col.Item().Text(signer.Title).FontSize(8).FontColor("#64748B");
            });
        }

        private void ComposeTrustPill(IContainer container, string accentHex)
        {
            var (label, bg, fg) = model.OrganizationTrustTier switch
            {
                TrustTier.OfficiallyVerified => ("OFFICIALLY VERIFIED", "#EFF6FF", "#1D4ED8"),
                TrustTier.DomainVerified => ("DOMAIN VERIFIED", "#ECFDF5", "#047857"),
                _ => ("DIGITAL CREDENTIAL", "#F8FAFC", accentHex)
            };

            container.Background(bg).Border(0.75f).BorderColor(fg).PaddingHorizontal(8).PaddingVertical(3)
                .Text(label).FontSize(7.5f).Bold().FontColor(fg);
        }

        private static void ComposeMetadataGrid(IContainer container, IReadOnlyList<(string Key, string Value)> metadata)
        {
            container.Row(row =>
            {
                row.Spacing(16);
                foreach (var (key, value) in metadata.Take(4))
                {
                    row.AutoItem().Background("#F8FAFC").Border(0.5f).BorderColor("#E2E8F0")
                        .PaddingHorizontal(10).PaddingVertical(6).Column(c =>
                        {
                            c.Item().Text(HumanizeKey(key).ToUpperInvariant()).FontSize(7).Bold().FontColor("#64748B");
                            c.Item().Text(value).FontSize(9.5f).SemiBold().FontColor("#0F172A");
                        });
                }
            });
        }

        private static void AddTableRow(TableDescriptor table, string label, string value)
        {
            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(6).PaddingRight(8)
                .Text(label).FontSize(9).Bold().FontColor("#475569");
            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(6)
                .Text(value).FontSize(9.5f).FontColor("#0F172A");
        }

        private string BuildDateLine()
        {
            var issued = model.IssuedAtUtc.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
            return model.ExpiresAtUtc.HasValue
                ? $"Issued: {issued}  •  Valid Until: {model.ExpiresAtUtc.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}"
                : $"Issued: {issued}";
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
                trimmed[1..].All(c => Uri.IsHexDigit(c)))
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

        private static BilingualLayoutConfig ParseBilingualConfig(string? layoutConfigJson)
        {
            if (string.IsNullOrWhiteSpace(layoutConfigJson))
            {
                return new BilingualLayoutConfig(false, null);
            }

            try
            {
                using var doc = JsonDocument.Parse(layoutConfigJson);
                var enabled = doc.RootElement.TryGetProperty("bilingual", out var b)
                    && b.ValueKind == JsonValueKind.True;
                var secondaryTitle = doc.RootElement.TryGetProperty("secondaryTitle", out var st)
                    && st.ValueKind == JsonValueKind.String
                    ? st.GetString()
                    : null;

                return new BilingualLayoutConfig(enabled, secondaryTitle);
            }
            catch
            {
                return new BilingualLayoutConfig(false, null);
            }
        }

        private sealed record BilingualLayoutConfig(bool Enabled, string? SecondaryTitle);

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
