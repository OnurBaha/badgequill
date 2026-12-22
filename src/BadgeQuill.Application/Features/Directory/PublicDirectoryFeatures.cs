using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Models;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Directory;

public sealed record DirectoryOrganizationHeaderDto(
    string Name,
    string Slug,
    string? LegalEntityName,
    string? WebsiteDomain,
    string PrimaryColor,
    string TrustTier,
    bool DnsVerified);

public sealed record PublicDirectoryEntryDto(
    string DocumentCode,
    string Title,
    string RecipientName,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    JsonElement Metadata,
    string VerifyUrl);

public sealed record PublicDirectoryResponse(
    DirectoryOrganizationHeaderDto Organization,
    PagedResult<PublicDirectoryEntryDto> Entries);

public sealed record GetPublicOrganizationDirectoryQuery(
    string OrgSlug,
    string? Search = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PublicDirectoryResponse>;

public sealed class GetPublicOrganizationDirectoryQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<GetPublicOrganizationDirectoryQuery, PublicDirectoryResponse>
{
    public async Task<PublicDirectoryResponse> Handle(
        GetPublicOrganizationDirectoryQuery request,
        CancellationToken cancellationToken)
    {
        var slug = TextNormalizer.NormalizeSlug(request.OrgSlug);
        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Slug == slug && o.EnablePublicDirectory, cancellationToken)
            ?? throw new NotFoundAppException("Public authorized directory is not available for this organization.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var query = dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Where(d =>
                d.OrganizationId == org.Id &&
                d.Category == DocumentCategory.Authorization &&
                d.Status == DocumentStatus.Issued &&
                (d.ExpiresAtUtc == null || d.ExpiresAtUtc > now));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(d =>
                d.RecipientName.ToLower().Contains(term) ||
                d.Title.ToLower().Contains(term) ||
                d.DocumentCode.ToLower().Contains(term) ||
                d.MetadataJson.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(d => d.RecipientName)
            .ThenByDescending(d => d.IssuedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new
            {
                d.DocumentCode,
                d.Title,
                d.RecipientName,
                d.IssuedAtUtc,
                d.ExpiresAtUtc,
                d.MetadataJson
            })
            .ToListAsync(cancellationToken);

        var verifyBase = brandOptions.Value.VerifyBaseUrl.TrimEnd('/');
        var items = rows.Select(r => new PublicDirectoryEntryDto(
            r.DocumentCode,
            r.Title,
            r.RecipientName,
            r.IssuedAtUtc,
            r.ExpiresAtUtc,
            ParseMetadataElement(r.MetadataJson),
            $"{verifyBase}/{r.DocumentCode}")).ToList();

        var header = new DirectoryOrganizationHeaderDto(
            org.Name,
            org.Slug,
            org.LegalEntityName,
            org.DnsVerifiedAtUtc.HasValue ? org.WebsiteDomain : null,
            org.PrimaryColor,
            org.TrustTier.ToString(),
            org.DnsVerifiedAtUtc.HasValue);

        return new PublicDirectoryResponse(header, new PagedResult<PublicDirectoryEntryDto>(items, page, pageSize, totalCount));
    }

    private static JsonElement ParseMetadataElement(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return JsonDocument.Parse("{}").RootElement.Clone();
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch
        {
            return JsonDocument.Parse("{}").RootElement.Clone();
        }
    }
}
