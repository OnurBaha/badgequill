using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Application.Abstractions;

public sealed record SignerRenderSnapshot(
    string FullName,
    string Title,
    byte[]? SignatureImageBytes);

public sealed record DocumentRenderModel(
    string BrandName,
    string OrganizationName,
    string? OrganizationLegalName,
    string? VerifiedDomain,
    string OrganizationPrimaryColor,
    TrustTier OrganizationTrustTier,
    byte[]? OrganizationLogoBytes,
    TemplateOrientation Orientation,
    TemplateBaseStyle BaseStyle,
    byte[]? BackgroundImageBytes,
    string LayoutConfigJson,
    string DocumentCode,
    DocumentCategory Category,
    string Title,
    string RecipientName,
    DateTime IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string MetadataJson,
    string VerifyUrl,
    string? PayloadSha256,
    SignerRenderSnapshot? PrimarySigner,
    SignerRenderSnapshot? SecondarySigner,
    string? WatermarkText = null);

public interface IDocumentRenderer
{
    byte[] RenderPdf(DocumentRenderModel model);
    byte[] RenderPng(DocumentRenderModel model);
}
