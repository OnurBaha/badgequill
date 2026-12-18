using System.Text.Encodings.Web;
using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Templates.Dtos;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Application.Features.Templates;

/// <summary>
/// Builds a complete DocumentRenderModel from frozen DocumentTemplateVersion snapshots,
/// loading content-addressed logo/background/signature bytes cleanly without mutating history.
/// </summary>
public static class DocumentRenderModelAssembler
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static async Task<DocumentRenderModel> AssembleForDocumentAsync(
        IssuedDocument document,
        Organization organization,
        DocumentTemplateVersion version,
        BrandOptions brandOptions,
        IBrandAssetStorageService assetStorage,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var logoBytes = await assetStorage.ReadImageAssetBytesAsync(organization.LogoPath, cancellationToken);
        var bgBytes = await assetStorage.ReadImageAssetBytesAsync(version.BackgroundImagePath, cancellationToken);
        var primarySigner = await LoadSignerSnapshotAsync(version.PrimarySignerSnapshotJson, assetStorage, cancellationToken);
        var secondarySigner = await LoadSignerSnapshotAsync(version.SecondarySignerSnapshotJson, assetStorage, cancellationToken);

        string? watermark = document.Status switch
        {
            DocumentStatus.Revoked => "REVOKED",
            DocumentStatus.Draft or DocumentStatus.PendingApproval => "DRAFT",
            DocumentStatus.Rejected => "REJECTED",
            DocumentStatus.Issued when document.ExpiresAtUtc.HasValue && document.ExpiresAtUtc.Value <= utcNow => "EXPIRED",
            _ => null
        };

        var verifyUrl = $"{brandOptions.VerifyBaseUrl.TrimEnd('/')}/{document.DocumentCode}";

        return new DocumentRenderModel(
            BrandName: brandOptions.BrandName,
            OrganizationName: organization.Name,
            OrganizationLegalName: organization.LegalEntityName,
            VerifiedDomain: organization.DnsVerifiedAtUtc.HasValue ? organization.WebsiteDomain : null,
            OrganizationPrimaryColor: organization.PrimaryColor,
            OrganizationTrustTier: organization.TrustTier,
            OrganizationLogoBytes: logoBytes,
            Orientation: version.Orientation,
            BaseStyle: version.BaseStyle,
            BackgroundImageBytes: bgBytes,
            LayoutConfigJson: version.LayoutConfigJson,
            DocumentCode: document.DocumentCode,
            Category: document.Category,
            Title: document.Title,
            RecipientName: document.RecipientName,
            IssuedAtUtc: document.IssuedAtUtc ?? document.CreatedAtUtc,
            ExpiresAtUtc: document.ExpiresAtUtc,
            MetadataJson: document.MetadataJson,
            VerifyUrl: verifyUrl,
            PayloadSha256: document.PayloadSha256,
            PrimarySigner: primarySigner,
            SecondarySigner: secondarySigner,
            WatermarkText: watermark);
    }

    public static async Task<DocumentRenderModel> AssemblePreviewAsync(
        Organization organization,
        DocumentTemplate template,
        DocumentTemplateVersion version,
        BrandOptions brandOptions,
        IBrandAssetStorageService assetStorage,
        DateTime utcNow,
        string? sampleRecipientName,
        string? sampleTitle,
        string? sampleMetadataJson,
        CancellationToken cancellationToken)
    {
        var logoBytes = await assetStorage.ReadImageAssetBytesAsync(organization.LogoPath, cancellationToken);
        var bgBytes = await assetStorage.ReadImageAssetBytesAsync(version.BackgroundImagePath, cancellationToken);
        var primarySigner = await LoadSignerSnapshotAsync(version.PrimarySignerSnapshotJson, assetStorage, cancellationToken);
        var secondarySigner = await LoadSignerSnapshotAsync(version.SecondarySignerSnapshotJson, assetStorage, cancellationToken);

        var sampleCode = $"{brandOptions.CodePrefix}-{utcNow.Year}-PREVIEW1";
        var verifyUrl = $"{brandOptions.VerifyBaseUrl.TrimEnd('/')}/{sampleCode}";

        return new DocumentRenderModel(
            BrandName: brandOptions.BrandName,
            OrganizationName: organization.Name,
            OrganizationLegalName: organization.LegalEntityName,
            VerifiedDomain: organization.DnsVerifiedAtUtc.HasValue ? organization.WebsiteDomain : null,
            OrganizationPrimaryColor: organization.PrimaryColor,
            OrganizationTrustTier: organization.TrustTier,
            OrganizationLogoBytes: logoBytes,
            Orientation: version.Orientation,
            BaseStyle: version.BaseStyle,
            BackgroundImageBytes: bgBytes,
            LayoutConfigJson: version.LayoutConfigJson,
            DocumentCode: sampleCode,
            Category: template.Category,
            Title: string.IsNullOrWhiteSpace(sampleTitle) ? template.Name : sampleTitle.Trim(),
            RecipientName: string.IsNullOrWhiteSpace(sampleRecipientName) ? "Ahmet Emre Çelik" : sampleRecipientName.Trim(),
            IssuedAtUtc: utcNow,
            ExpiresAtUtc: template.DefaultValidityDays.HasValue ? utcNow.AddDays(template.DefaultValidityDays.Value) : null,
            MetadataJson: string.IsNullOrWhiteSpace(sampleMetadataJson) ? """{"programCode":"PREVIEW-01","grade":"A+"}""" : sampleMetadataJson,
            VerifyUrl: verifyUrl,
            PayloadSha256: "0000000000000000preview000000000",
            PrimarySigner: primarySigner,
            SecondarySigner: secondarySigner,
            WatermarkText: "PREVIEW");
    }

    public static string? SerializeSignerSnapshot(OrganizationSigner? signer)
    {
        if (signer is null)
        {
            return null;
        }

        return JsonSerializer.Serialize(
            new SignerSnapshotDto(signer.FullName, signer.Title, signer.SignatureImagePath),
            WebJson);
    }

    private static async Task<SignerRenderSnapshot?> LoadSignerSnapshotAsync(
        string? snapshotJson,
        IBrandAssetStorageService assetStorage,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(snapshotJson))
        {
            return null;
        }

        try
        {
            var dto = JsonSerializer.Deserialize<SignerSnapshotDto>(snapshotJson, WebJson);
            if (dto is null)
            {
                return null;
            }

            var sigBytes = await assetStorage.ReadImageAssetBytesAsync(dto.SignatureImagePath, cancellationToken);
            return new SignerRenderSnapshot(dto.FullName, dto.Title, sigBytes);
        }
        catch
        {
            return null;
        }
    }
}
