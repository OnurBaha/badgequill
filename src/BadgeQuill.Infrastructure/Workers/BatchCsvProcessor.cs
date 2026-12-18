using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BadgeQuill.Infrastructure.Workers;

/// <summary>
/// Streaming CsvHelper batch processor that parses standard credential columns plus arbitrary
/// vertical-specific columns into canonical MetadataJson, collecting per-row validation errors
/// without aborting valid rows.
/// </summary>
public sealed class BatchCsvProcessor(
    IApplicationDbContext dbContext,
    IBrandAssetStorageService assetStorage,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IDateTimeProvider dateTimeProvider,
    ILogger<BatchCsvProcessor> logger) : IBatchCsvProcessor
{
    private static readonly HashSet<string> StandardColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "RecipientName",
        "RecipientEmail",
        "Title",
        "ExpiresAtUtc",
        "ExpiresAt"
    };

    public async Task ProcessBatchAsync(BatchJobMessage job, CancellationToken cancellationToken = default)
    {
        var batch = await dbContext.IssuanceBatches
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .FirstOrDefaultAsync(b => b.Id == job.BatchId && b.OrganizationId == job.OrganizationId, cancellationToken);

        if (batch is null)
        {
            logger.LogWarning("Batch {BatchId} not found for processing.", job.BatchId);
            return;
        }

        batch.Status = BatchStatus.Processing;
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var org = await dbContext.Organizations
                .FirstOrDefaultAsync(o => o.Id == job.OrganizationId, cancellationToken)
                ?? throw new InvalidOperationException($"Organization {job.OrganizationId} not found.");

            var creator = await dbContext.Users
                .IgnoreQueryFilters([QueryFilterNames.Tenant])
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == job.CreatedByUserId, cancellationToken)
                ?? throw new InvalidOperationException($"User {job.CreatedByUserId} not found.");

            var templateVersion = await dbContext.DocumentTemplateVersions
                .IgnoreQueryFilters([QueryFilterNames.Tenant])
                .AsNoTracking()
                .Include(v => v.Template)
                .FirstOrDefaultAsync(v => v.Id == job.TemplateVersionId && v.OrganizationId == job.OrganizationId, cancellationToken)
                ?? throw new InvalidOperationException($"TemplateVersion {job.TemplateVersionId} not found.");

            var requiresApproval = org.RequireApprovalWorkflow && creator.Role == UserRole.Issuer;
            var now = dateTimeProvider.UtcNowMicrosecondPrecision;

            var rowErrors = new List<BatchRowError>();
            var createdDocuments = new List<IssuedDocument>();

            await using var csvStream = await assetStorage.OpenBatchCsvReadStreamAsync(job.CsvStorageKey, cancellationToken);
            using var reader = new StreamReader(csvStream);
            var csvConfig = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = true,
                TrimOptions = TrimOptions.Trim,
                HeaderValidated = null,
                MissingFieldFound = null,
                BadDataFound = null
            };
            using var csv = new CsvReader(reader, csvConfig);

            if (!await csv.ReadAsync() || !csv.ReadHeader())
            {
                throw new InvalidOperationException("CSV file is missing a header row.");
            }

            var headers = csv.HeaderRecord ?? [];
            var rowNumber = 1;

            while (await csv.ReadAsync())
            {
                rowNumber++;
                batch.TotalCount++;

                try
                {
                    var recipientName = ReadField(csv, headers, "RecipientName");
                    if (string.IsNullOrWhiteSpace(recipientName))
                    {
                        rowErrors.Add(new BatchRowError(rowNumber, "RecipientName is required."));
                        batch.FailedCount++;
                        batch.ProcessedCount++;
                        continue;
                    }

                    var title = ReadField(csv, headers, "Title");
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        title = templateVersion.Template.Name;
                    }

                    var recipientEmail = ReadField(csv, headers, "RecipientEmail");
                    if (!string.IsNullOrWhiteSpace(recipientEmail) && !recipientEmail.Contains('@'))
                    {
                        rowErrors.Add(new BatchRowError(rowNumber, $"Invalid RecipientEmail '{recipientEmail}'."));
                        batch.FailedCount++;
                        batch.ProcessedCount++;
                        continue;
                    }

                    var rawExpiry = ReadField(csv, headers, "ExpiresAtUtc") ?? ReadField(csv, headers, "ExpiresAt");
                    DateTime? expiresAtUtc = null;
                    if (!string.IsNullOrWhiteSpace(rawExpiry))
                    {
                        if (!DateTime.TryParse(rawExpiry, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedExpiry))
                        {
                            rowErrors.Add(new BatchRowError(rowNumber, $"Invalid expiry date '{rawExpiry}'. Use ISO-8601 format (yyyy-MM-dd)."));
                            batch.FailedCount++;
                            batch.ProcessedCount++;
                            continue;
                        }

                        expiresAtUtc = DateTimePrecision.TruncateToMicroseconds(parsedExpiry);
                    }
                    else if (templateVersion.Template.DefaultValidityDays.HasValue)
                    {
                        expiresAtUtc = now.AddDays(templateVersion.Template.DefaultValidityDays.Value);
                    }

                    // Collect all non-standard CSV columns into canonical MetadataJson
                    var metadataObj = new JsonObject();
                    foreach (var header in headers)
                    {
                        if (string.IsNullOrWhiteSpace(header) || StandardColumns.Contains(header))
                        {
                            continue;
                        }

                        var value = csv.GetField(header);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            metadataObj[header.Trim()] = TextNormalizer.NormalizeUnicode(value);
                        }
                    }

                    var normalizedMetadata = CanonicalPayloadBuilder.NormalizeMetadataJson(metadataObj.ToJsonString());
                    var docStatus = requiresApproval ? DocumentStatus.PendingApproval : DocumentStatus.Issued;

                    var doc = new IssuedDocument
                    {
                        OrganizationId = org.Id,
                        TemplateVersionId = templateVersion.Id,
                        BatchId = batch.Id,
                        CreatedByUserId = creator.Id,
                        ApprovedByUserId = docStatus == DocumentStatus.Issued ? creator.Id : null,
                        DocumentCode = codeGenerator.GenerateDocumentCode(now.Year),
                        Category = templateVersion.Template.Category,
                        Title = TextNormalizer.NormalizeUnicode(title),
                        RecipientName = TextNormalizer.NormalizeUnicode(recipientName),
                        RecipientEmail = string.IsNullOrWhiteSpace(recipientEmail) ? null : recipientEmail.Trim(),
                        IssuedAtUtc = docStatus == DocumentStatus.Issued ? now : null,
                        ExpiresAtUtc = expiresAtUtc,
                        Status = docStatus,
                        MetadataJson = normalizedMetadata
                    };

                    if (docStatus == DocumentStatus.Issued)
                    {
                        cryptoService.SignIssuedDocument(doc, org);
                    }

                    createdDocuments.Add(doc);
                    batch.SuccessCount++;
                    batch.ProcessedCount++;
                }
                catch (Exception rowEx)
                {
                    rowErrors.Add(new BatchRowError(rowNumber, rowEx.Message));
                    batch.FailedCount++;
                    batch.ProcessedCount++;
                }
            }

            if (createdDocuments.Count > 0)
            {
                dbContext.IssuedDocuments.AddRange(createdDocuments);
            }

            batch.ErrorSummaryJson = rowErrors.Count > 0 ? JsonSerializer.Serialize(rowErrors) : null;
            batch.Status = (batch.SuccessCount, batch.FailedCount, requiresApproval) switch
            {
                (0, > 0, _) => BatchStatus.Failed,
                (0, 0, _) => BatchStatus.Failed,
                (> 0, > 0, _) => BatchStatus.PartiallyCompleted,
                (> 0, 0, true) => BatchStatus.PendingApproval,
                _ => BatchStatus.Completed
            };

            dbContext.AuditLogs.Add(new AuditLog
            {
                OrganizationId = org.Id,
                UserId = creator.Id,
                Action = "CsvBatchProcessed",
                EntityType = nameof(IssuanceBatch),
                EntityId = batch.Id.ToString(),
                DetailsJson = $$"""{"total":{{batch.TotalCount}},"success":{{batch.SuccessCount}},"failed":{{batch.FailedCount}},"status":"{{batch.Status}}"}"""
            });

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "CSV batch {BatchId} processing failed.", batch.Id);
            batch.Status = BatchStatus.Failed;
            batch.ErrorSummaryJson = JsonSerializer.Serialize(new[] { new BatchRowError(0, ex.Message) });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static string? ReadField(CsvReader csv, string[] headers, string columnName)
    {
        var match = headers.FirstOrDefault(h => string.Equals(h, columnName, StringComparison.OrdinalIgnoreCase));
        return match is null ? null : csv.GetField(match);
    }

    private sealed record BatchRowError(int Row, string Error);
}
