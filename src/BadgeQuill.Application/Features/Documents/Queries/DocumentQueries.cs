using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Documents.Dtos;
using BadgeQuill.Application.Features.Templates;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Models;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Documents.Queries;

public sealed record GetDocumentsQuery(
    DocumentStatus? Status = null,
    DocumentCategory? Category = null,
    string? Search = null,
    int? ExpiringWithinDays = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedResult<DocumentListItemDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetDocumentsQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<GetDocumentsQuery, PagedResult<DocumentListItemDto>>
{
    public async Task<PagedResult<DocumentListItemDto>> Handle(
        GetDocumentsQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        var query = dbContext.IssuedDocuments.AsNoTracking();

        if (request.Status.HasValue)
        {
            query = query.Where(d => d.Status == request.Status.Value);
        }

        if (request.Category.HasValue)
        {
            query = query.Where(d => d.Category == request.Category.Value);
        }

        if (request.ExpiringWithinDays.HasValue && request.ExpiringWithinDays.Value > 0)
        {
            var cutoff = now.AddDays(request.ExpiringWithinDays.Value);
            query = query.Where(d =>
                d.Status == DocumentStatus.Issued &&
                d.ExpiresAtUtc != null &&
                d.ExpiresAtUtc >= now &&
                d.ExpiresAtUtc <= cutoff);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(d =>
                d.DocumentCode.ToLower().Contains(term) ||
                d.RecipientName.ToLower().Contains(term) ||
                d.Title.ToLower().Contains(term) ||
                (d.NormalizedRecipientEmail != null && d.NormalizedRecipientEmail.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(d => d.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new DocumentListItemDto(
                d.Id,
                d.DocumentCode,
                d.Category.ToString(),
                d.Title,
                d.RecipientName,
                d.RecipientEmail,
                d.Status.ToString(),
                d.IssuedAtUtc,
                d.ExpiresAtUtc,
                d.RevokedAtUtc,
                d.BatchId,
                d.RenewedFromDocumentId,
                d.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<DocumentListItemDto>(items, page, pageSize, totalCount);
    }
}

public sealed record GetDocumentByIdQuery(Guid DocumentId)
    : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetDocumentByIdQueryHandler(
    IApplicationDbContext dbContext,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetDocumentByIdQuery, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(GetDocumentByIdQuery request, CancellationToken cancellationToken)
    {
        var doc = await dbContext.IssuedDocuments
            .AsNoTracking()
            .Include(d => d.RenewedFromDocument)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Document not found.");

        var supersededByCode = await dbContext.IssuedDocuments
            .AsNoTracking()
            .Where(d => d.RenewedFromDocumentId == doc.Id && d.Status == DocumentStatus.Issued)
            .OrderByDescending(d => d.IssuedAtUtc)
            .Select(d => d.DocumentCode)
            .FirstOrDefaultAsync(cancellationToken);

        var humanScans = await dbContext.VerificationLogs
            .AsNoTracking()
            .LongCountAsync(v => v.IssuedDocumentId == doc.Id && !v.IsBotSuspected, cancellationToken);

        var verifyUrl = $"{brandOptions.Value.VerifyBaseUrl.TrimEnd('/')}/{doc.DocumentCode}";

        return new DocumentDetailDto(
            doc.Id,
            doc.TemplateVersionId,
            doc.BatchId,
            doc.RenewedFromDocumentId,
            doc.RenewedFromDocument?.DocumentCode,
            supersededByCode,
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
            humanScans,
            verifyUrl,
            doc.CreatedAtUtc,
            doc.UpdatedAtUtc);
    }
}

public sealed record RenderDocumentBinaryQuery(Guid DocumentId, bool AsPng)
    : IRequest<RenderedBinaryFile>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class RenderDocumentBinaryQueryHandler(
    IApplicationDbContext dbContext,
    IBrandAssetStorageService assetStorage,
    IDocumentRenderer renderer,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<RenderDocumentBinaryQuery, RenderedBinaryFile>
{
    public async Task<RenderedBinaryFile> Handle(
        RenderDocumentBinaryQuery request,
        CancellationToken cancellationToken)
    {
        var doc = await dbContext.IssuedDocuments
            .AsNoTracking()
            .Include(d => d.Organization)
            .Include(d => d.TemplateVersion)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Document not found.");

        var renderModel = await DocumentRenderModelAssembler.AssembleForDocumentAsync(
            doc,
            doc.Organization,
            doc.TemplateVersion,
            brandOptions.Value,
            assetStorage,
            dateTimeProvider.UtcNowMicrosecondPrecision,
            cancellationToken);

        return request.AsPng
            ? new RenderedBinaryFile(renderer.RenderPng(renderModel), "image/png", $"{doc.DocumentCode}.png")
            : new RenderedBinaryFile(renderer.RenderPdf(renderModel), "application/pdf", $"{doc.DocumentCode}.pdf");
    }
}

public sealed record RenderPublicDocumentBinaryQuery(string DocumentCode, bool AsPng)
    : IRequest<RenderedBinaryFile>;

public sealed class RenderPublicDocumentBinaryQueryHandler(
    IApplicationDbContext dbContext,
    IBrandAssetStorageService assetStorage,
    IDocumentRenderer renderer,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<RenderPublicDocumentBinaryQuery, RenderedBinaryFile>
{
    public async Task<RenderedBinaryFile> Handle(
        RenderPublicDocumentBinaryQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = request.DocumentCode.Trim().ToUpperInvariant();

        var doc = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Include(d => d.Organization)
            .Include(d => d.TemplateVersion)
            .FirstOrDefaultAsync(
                d => d.DocumentCode == normalizedCode &&
                     (d.Status == DocumentStatus.Issued || d.Status == DocumentStatus.Revoked),
                cancellationToken)
            ?? throw new NotFoundAppException("Published document not found.");

        var renderModel = await DocumentRenderModelAssembler.AssembleForDocumentAsync(
            doc,
            doc.Organization,
            doc.TemplateVersion,
            brandOptions.Value,
            assetStorage,
            dateTimeProvider.UtcNowMicrosecondPrecision,
            cancellationToken);

        return request.AsPng
            ? new RenderedBinaryFile(renderer.RenderPng(renderModel), "image/png", $"{doc.DocumentCode}.png")
            : new RenderedBinaryFile(renderer.RenderPdf(renderModel), "application/pdf", $"{doc.DocumentCode}.pdf");
    }
}
