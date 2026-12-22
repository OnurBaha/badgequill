using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Documents.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Documents.Historical;

public sealed record HistoricalImportRowError(int RowNumber, string Error);

public sealed record HistoricalImportCsvResultDto(
    int TotalRows,
    int ImportedCount,
    int FailedCount,
    IReadOnlyList<string> ImportedDocumentCodes,
    IReadOnlyList<HistoricalImportRowError> Errors);

// 1. Single Historical Document Import (preserves historical IssuedAtUtc inside Ed25519 + HMAC payload)
public sealed record ImportHistoricalDocumentCommand(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime HistoricalIssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string? LegacyCode,
    string? MetadataJson,
    string? ClientIp = null) : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class ImportHistoricalDocumentCommandValidator : AbstractValidator<ImportHistoricalDocumentCommand>
{
    public ImportHistoricalDocumentCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MinimumLength(2).MaximumLength(240);
        RuleFor(x => x.RecipientName).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.RecipientEmail).EmailAddress().MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.RecipientEmail));
        RuleFor(x => x.LegacyCode).MaximumLength(100);
    }
}

public sealed class ImportHistoricalDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<ImportHistoricalDocumentCommand, DocumentDetailDto>
{
    private static readonly JsonSerializerOptions SafeJsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task<DocumentDetailDto> Handle(
        ImportHistoricalDocumentCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        var issuedUtc = DateTimePrecision.TruncateToMicroseconds(request.HistoricalIssuedAtUtc.ToUniversalTime());
        if (issuedUtc > now)
        {
            throw new ValidationAppException(nameof(request.HistoricalIssuedAtUtc), "Historical issue date cannot be in the future.");
        }

        if (issuedUtc < now.AddYears(-30))
        {
            throw new ValidationAppException(nameof(request.HistoricalIssuedAtUtc), "Historical issue date cannot be older than 30 years.");
        }

        DateTime? expiresUtc = request.ExpiresAtUtc.HasValue
            ? DateTimePrecision.TruncateToMicroseconds(request.ExpiresAtUtc.Value.ToUniversalTime())
            : null;

        if (expiresUtc.HasValue && expiresUtc.Value <= issuedUtc)
        {
            throw new ValidationAppException(nameof(request.ExpiresAtUtc), "Expiration date must be after the historical issue date.");
        }

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        var mergedMetadata = MergeHistoricalMetadata(request.MetadataJson, request.LegacyCode);
        var docCode = codeGenerator.GenerateDocumentCode(issuedUtc.Year);

        var doc = new IssuedDocument
        {
            OrganizationId = orgId,
            TemplateVersionId = latestVersion.Id,
            CreatedByUserId = userId,
            ApprovedByUserId = userId,
            DocumentCode = docCode,
            Category = template.Category,
            Title = request.Title.Trim(),
            RecipientName = request.RecipientName.Trim(),
            RecipientEmail = string.IsNullOrWhiteSpace(request.RecipientEmail) ? null : request.RecipientEmail.Trim(),
            IssuedAtUtc = issuedUtc,
            ExpiresAtUtc = expiresUtc,
            Status = DocumentStatus.Issued,
            MetadataJson = mergedMetadata
        };

        cryptoService.SignIssuedDocument(doc, org);

        dbContext.IssuedDocuments.Add(doc);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "HistoricalDocumentImported",
            EntityType = nameof(IssuedDocument),
            EntityId = doc.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}","historicalIssuedAtUtc":"{{issuedUtc:O}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var verifyBase = brandOptions.Value.VerifyBaseUrl.TrimEnd('/');
        return new DocumentDetailDto(
            doc.Id,
            doc.TemplateVersionId,
            doc.BatchId,
            doc.RenewedFromDocumentId,
            null,
            null,
            doc.DocumentCode,
            doc.Category.ToString(),
            doc.Title,
            doc.RecipientName,
            doc.RecipientEmail,
            doc.Status.ToString(),
            doc.IssuedAtUtc,
            doc.ExpiresAtUtc,
            doc.RejectionReason,
            doc.RevokedAtUtc,
            doc.RevocationReason,
            doc.MetadataJson,
            doc.SigningKeyId,
            doc.PayloadSha256,
            doc.IsPublicInWallet,
            0,
            $"{verifyBase}/{doc.DocumentCode}",
            doc.CreatedAtUtc,
            doc.UpdatedAtUtc);
    }

    internal static string MergeHistoricalMetadata(string? baseJson, string? legacyCode)
    {
        JsonObject obj;
        if (!string.IsNullOrWhiteSpace(baseJson))
        {
            try
            {
                obj = JsonNode.Parse(baseJson) as JsonObject ?? new JsonObject();
            }
            catch
            {
                throw new ValidationAppException("MetadataJson", "MetadataJson must be a valid JSON object.");
            }
        }
        else
        {
            obj = new JsonObject();
        }

        obj["historicalImport"] = true;
        if (!string.IsNullOrWhiteSpace(legacyCode))
        {
            obj["legacyCode"] = legacyCode.Trim();
        }

        return obj.ToJsonString(SafeJsonOpts);
    }
}

// 2. Bulk Historical CSV Archive Import (up to 250 records per upload)
public sealed record ImportHistoricalCsvCommand(
    Guid TemplateId,
    Stream CsvStream,
    string FileName,
    string? ClientIp = null) : IRequest<HistoricalImportCsvResultDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class ImportHistoricalCsvCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<ImportHistoricalCsvCommand, HistoricalImportCsvResultDto>
{
    private static readonly HashSet<string> StandardColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "RecipientName",
        "RecipientEmail",
        "Title",
        "IssuedAtUtc",
        "IssuedAt",
        "ExpiresAtUtc",
        "ExpiresAt",
        "LegacyCode"
    };

    public async Task<HistoricalImportCsvResultDto> Handle(
        ImportHistoricalCsvCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        using var reader = new StreamReader(request.CsvStream, leaveOpen: true);
        var headerLine = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            throw new ValidationAppException("CsvFile", "CSV file must contain a header row.");
        }

        var headers = ParseCsvLine(headerLine).Select(h => h.Trim()).ToArray();
        var importedCodes = new List<string>();
        var errors = new List<HistoricalImportRowError>();
        var rowNumber = 1;
        var totalRows = 0;

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            rowNumber++;
            totalRows++;

            if (totalRows > 250)
            {
                errors.Add(new HistoricalImportRowError(rowNumber, "Maximum 250 historical records per CSV upload."));
                break;
            }

            var fields = ParseCsvLine(line);

            var recipientName = ReadField(fields, headers, "RecipientName");
            if (string.IsNullOrWhiteSpace(recipientName))
            {
                errors.Add(new HistoricalImportRowError(rowNumber, "RecipientName is required."));
                continue;
            }

            var issuedRaw = ReadField(fields, headers, "IssuedAtUtc") ?? ReadField(fields, headers, "IssuedAt");
            if (string.IsNullOrWhiteSpace(issuedRaw) ||
                !DateTime.TryParse(issuedRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedIssued))
            {
                errors.Add(new HistoricalImportRowError(rowNumber, "Valid historical IssuedAtUtc date (YYYY-MM-DD) is required."));
                continue;
            }

            var issuedUtc = DateTimePrecision.TruncateToMicroseconds(parsedIssued);
            if (issuedUtc > now || issuedUtc < now.AddYears(-30))
            {
                errors.Add(new HistoricalImportRowError(rowNumber, "IssuedAtUtc must be between 30 years ago and today."));
                continue;
            }

            DateTime? expiresUtc = null;
            var expiresRaw = ReadField(fields, headers, "ExpiresAtUtc") ?? ReadField(fields, headers, "ExpiresAt");
            if (!string.IsNullOrWhiteSpace(expiresRaw))
            {
                if (!DateTime.TryParse(expiresRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedExpires))
                {
                    errors.Add(new HistoricalImportRowError(rowNumber, "ExpiresAtUtc has invalid date format."));
                    continue;
                }

                expiresUtc = DateTimePrecision.TruncateToMicroseconds(parsedExpires);
                if (expiresUtc <= issuedUtc)
                {
                    errors.Add(new HistoricalImportRowError(rowNumber, "ExpiresAtUtc must be after IssuedAtUtc."));
                    continue;
                }
            }

            var title = ReadField(fields, headers, "Title");
            if (string.IsNullOrWhiteSpace(title))
            {
                title = template.Name;
            }

            var recipientEmail = ReadField(fields, headers, "RecipientEmail");
            var legacyCode = ReadField(fields, headers, "LegacyCode");

            var metaObj = new JsonObject();
            foreach (var h in headers)
            {
                if (string.IsNullOrWhiteSpace(h) || StandardColumns.Contains(h)) continue;
                var val = ReadField(fields, headers, h);
                if (!string.IsNullOrWhiteSpace(val))
                {
                    metaObj[h.Trim()] = val;
                }
            }

            var mergedMeta = ImportHistoricalDocumentCommandHandler.MergeHistoricalMetadata(
                metaObj.ToJsonString(),
                legacyCode);

            var doc = new IssuedDocument
            {
                OrganizationId = orgId,
                TemplateVersionId = latestVersion.Id,
                CreatedByUserId = userId,
                ApprovedByUserId = userId,
                DocumentCode = codeGenerator.GenerateDocumentCode(issuedUtc.Year),
                Category = template.Category,
                Title = title.Trim(),
                RecipientName = recipientName.Trim(),
                RecipientEmail = string.IsNullOrWhiteSpace(recipientEmail) ? null : recipientEmail.Trim(),
                IssuedAtUtc = issuedUtc,
                ExpiresAtUtc = expiresUtc,
                Status = DocumentStatus.Issued,
                MetadataJson = mergedMeta
            };

            cryptoService.SignIssuedDocument(doc, org);
            dbContext.IssuedDocuments.Add(doc);
            importedCodes.Add(doc.DocumentCode);
        }

        if (importedCodes.Count > 0)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                OrganizationId = orgId,
                UserId = userId,
                Action = "HistoricalArchiveCsvImported",
                EntityType = nameof(IssuedDocument),
                EntityId = template.Id.ToString(),
                DetailsJson = $$"""{"importedCount":{{importedCodes.Count}},"failedCount":{{errors.Count}}}""",
                IpHmac = ipHashService.HashIpAddress(request.ClientIp)
            });

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new HistoricalImportCsvResultDto(
            totalRows,
            importedCodes.Count,
            errors.Count,
            importedCodes,
            errors);
    }

    private static string? ReadField(IReadOnlyList<string> fields, string[] headers, string name)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            if (string.Equals(headers[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i < fields.Count ? fields[i].Trim() : null;
            }
        }

        return null;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        result.Add(current.ToString());
        return result;
    }
}
