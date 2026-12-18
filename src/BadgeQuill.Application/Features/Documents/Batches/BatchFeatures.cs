using System.IO.Compression;
using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Documents.Dtos;
using BadgeQuill.Application.Features.Templates;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Documents.Batches;

public sealed record EnqueueCsvBatchCommand(
    Guid TemplateId,
    string BatchName,
    Stream CsvStream,
    string OriginalFileName,
    string? ClientIp = null) : IRequest<BatchSummaryDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class EnqueueCsvBatchCommandValidator : AbstractValidator<EnqueueCsvBatchCommand>
{
    public EnqueueCsvBatchCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.BatchName).NotEmpty().MinimumLength(2).MaximumLength(250);
        RuleFor(x => x.CsvStream).NotNull();
        RuleFor(x => x.OriginalFileName).NotEmpty();
    }
}

public sealed class EnqueueCsvBatchCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IBrandAssetStorageService assetStorage,
    IBatchJobQueue jobQueue,
    IIpHashService ipHashService)
    : IRequestHandler<EnqueueCsvBatchCommand, BatchSummaryDto>
{
    public async Task<BatchSummaryDto> Handle(EnqueueCsvBatchCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken)
            ?? throw new NotFoundAppException("Active template not found.");

        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        var storedCsv = await assetStorage.SaveBatchCsvAsync(
            orgId,
            request.OriginalFileName,
            request.CsvStream,
            cancellationToken);

        var batch = new IssuanceBatch
        {
            OrganizationId = orgId,
            TemplateVersionId = latestVersion.Id,
            CreatedByUserId = userId,
            BatchName = TextNormalizer.NormalizeUnicode(request.BatchName),
            Status = BatchStatus.Queued
        };

        dbContext.IssuanceBatches.Add(batch);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "CsvBatchEnqueued",
            EntityType = nameof(IssuanceBatch),
            EntityId = batch.Id.ToString(),
            DetailsJson = $$"""{"batchName":"{{batch.BatchName}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        await jobQueue.EnqueueAsync(
            new BatchJobMessage(batch.Id, orgId, latestVersion.Id, userId, storedCsv.StorageKey),
            cancellationToken);

        return MapBatch(batch);
    }

    internal static BatchSummaryDto MapBatch(IssuanceBatch b) => new(
        b.Id,
        b.TemplateVersionId,
        b.BatchName,
        b.TotalCount,
        b.ProcessedCount,
        b.SuccessCount,
        b.FailedCount,
        b.Status.ToString(),
        b.ErrorSummaryJson,
        b.CreatedAtUtc,
        b.UpdatedAtUtc);
}

public sealed record GetBatchesQuery(int Page = 1, int PageSize = 20)
    : IRequest<IReadOnlyList<BatchSummaryDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetBatchesQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetBatchesQuery, IReadOnlyList<BatchSummaryDto>>
{
    public async Task<IReadOnlyList<BatchSummaryDto>> Handle(
        GetBatchesQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        return await dbContext.IssuanceBatches
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new BatchSummaryDto(
                b.Id,
                b.TemplateVersionId,
                b.BatchName,
                b.TotalCount,
                b.ProcessedCount,
                b.SuccessCount,
                b.FailedCount,
                b.Status.ToString(),
                b.ErrorSummaryJson,
                b.CreatedAtUtc,
                b.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}

public sealed record GetBatchByIdQuery(Guid BatchId) : IRequest<BatchSummaryDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetBatchByIdQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetBatchByIdQuery, BatchSummaryDto>
{
    public async Task<BatchSummaryDto> Handle(GetBatchByIdQuery request, CancellationToken cancellationToken)
    {
        var batch = await dbContext.IssuanceBatches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == request.BatchId, cancellationToken)
            ?? throw new NotFoundAppException("Issuance batch not found.");

        return EnqueueCsvBatchCommandHandler.MapBatch(batch);
    }
}

public sealed record DownloadBatchZipQuery(Guid BatchId) : IRequest<RenderedBinaryFile>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class DownloadBatchZipQueryHandler(
    IApplicationDbContext dbContext,
    IBrandAssetStorageService assetStorage,
    IDocumentRenderer renderer,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<DownloadBatchZipQuery, RenderedBinaryFile>
{
    public async Task<RenderedBinaryFile> Handle(DownloadBatchZipQuery request, CancellationToken cancellationToken)
    {
        var batch = await dbContext.IssuanceBatches
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == request.BatchId, cancellationToken)
            ?? throw new NotFoundAppException("Issuance batch not found.");

        var documents = await dbContext.IssuedDocuments
            .AsNoTracking()
            .Include(d => d.Organization)
            .Include(d => d.TemplateVersion)
            .Where(d => d.BatchId == batch.Id)
            .OrderBy(d => d.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        if (documents.Count == 0)
        {
            throw new BusinessRuleAppException("This batch has no generated documents available for download.", "batch_empty");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        using var zipStream = new MemoryStream();

        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var summaryCsv = new StringBuilder();
            summaryCsv.AppendLine("DocumentCode,RecipientName,RecipientEmail,Title,Status,IssuedAtUtc,ExpiresAtUtc,VerifyUrl");

            foreach (var doc in documents)
            {
                var renderModel = await DocumentRenderModelAssembler.AssembleForDocumentAsync(
                    doc,
                    doc.Organization,
                    doc.TemplateVersion,
                    brandOptions.Value,
                    assetStorage,
                    now,
                    cancellationToken);

                var pdfBytes = renderer.RenderPdf(renderModel);
                var safeName = SanitizeFileName($"{doc.DocumentCode}_{doc.RecipientName}");
                var entry = archive.CreateEntry($"{safeName}.pdf", CompressionLevel.Optimal);

                await using (var entryStream = entry.Open())
                {
                    await entryStream.WriteAsync(pdfBytes, cancellationToken);
                }

                summaryCsv.AppendLine(
                    $"{CsvEscape(doc.DocumentCode)},{CsvEscape(doc.RecipientName)},{CsvEscape(doc.RecipientEmail ?? "")},{CsvEscape(doc.Title)},{doc.Status},{doc.IssuedAtUtc:O},{doc.ExpiresAtUtc:O},{CsvEscape(renderModel.VerifyUrl)}");
            }

            var manifestEntry = archive.CreateEntry("summary.csv", CompressionLevel.Optimal);
            await using (var manifestStream = manifestEntry.Open())
            {
                var bom = Encoding.UTF8.GetPreamble();
                var csvBytes = Encoding.UTF8.GetBytes(summaryCsv.ToString());
                await manifestStream.WriteAsync(bom, cancellationToken);
                await manifestStream.WriteAsync(csvBytes, cancellationToken);
            }
        }

        var zipFileName = $"{SanitizeFileName(batch.BatchName)}_{batch.Id.ToString("N")[..8]}.zip";
        return new RenderedBinaryFile(zipStream.ToArray(), "application/zip", zipFileName);
    }

    private static string SanitizeFileName(string input)
    {
        var chars = input.Trim()
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')
            .ToArray();
        var cleaned = new string(chars).Trim('_');
        return cleaned.Length > 80 ? cleaned[..80] : (string.IsNullOrEmpty(cleaned) ? "document" : cleaned);
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
