namespace BadgeQuill.Application.Features.Documents.Dtos;

public sealed record DocumentListItemDto(
    Guid Id,
    string DocumentCode,
    string Category,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    string Status,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    Guid? BatchId,
    Guid? RenewedFromDocumentId,
    DateTime CreatedAtUtc);

public sealed record DocumentDetailDto(
    Guid Id,
    Guid TemplateVersionId,
    Guid? BatchId,
    Guid? RenewedFromDocumentId,
    string? RenewedFromDocumentCode,
    string? SupersededByDocumentCode,
    string DocumentCode,
    string Category,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    string Status,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string? RejectionReason,
    DateTime? RevokedAtUtc,
    string? RevocationReason,
    string MetadataJson,
    string? SigningKeyId,
    string? PayloadSha256,
    bool IsPublicInWallet,
    long HumanVerificationCount,
    string VerifyUrl,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record BatchSummaryDto(
    Guid Id,
    Guid TemplateVersionId,
    string BatchName,
    int TotalCount,
    int ProcessedCount,
    int SuccessCount,
    int FailedCount,
    string Status,
    string? ErrorSummaryJson,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record RenderedBinaryFile(
    byte[] Bytes,
    string ContentType,
    string FileName);
