using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Analytics;

public sealed record AnalyticsOverviewDto(
    AnalyticsKpiDto Kpis,
    IReadOnlyDictionary<string, int> CategoryBreakdown,
    IReadOnlyList<DailyScanTrendPointDto> DailyScanTrend,
    IReadOnlyList<TopVerifiedDocumentDto> TopVerifiedDocuments,
    IReadOnlyList<ExpiringDocumentItemDto> ExpiringSoonDocuments,
    IReadOnlyList<RecentAuditItemDto> RecentAuditFeed);

public sealed record AnalyticsKpiDto(
    int TotalDocuments,
    int ActiveValidDocuments,
    int PendingApprovalDocuments,
    int RevokedDocuments,
    int ExpiredDocuments,
    int ExpiringWithin30Days,
    long HumanScansLast30Days,
    long BotScansLast30Days);

public sealed record DailyScanTrendPointDto(
    string Date,
    int HumanScans,
    int BotScans);

public sealed record TopVerifiedDocumentDto(
    Guid DocumentId,
    string DocumentCode,
    string Title,
    string RecipientName,
    int HumanScanCount);

public sealed record ExpiringDocumentItemDto(
    Guid DocumentId,
    string DocumentCode,
    string Title,
    string RecipientName,
    string Category,
    DateTime ExpiresAtUtc,
    int DaysRemaining);

public sealed record RecentAuditItemDto(
    Guid Id,
    string Action,
    string EntityType,
    string EntityId,
    DateTime CreatedAtUtc);

public sealed record GetAnalyticsOverviewQuery(int TrendDays = 30)
    : IRequest<AnalyticsOverviewDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetAnalyticsOverviewQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<GetAnalyticsOverviewQuery, AnalyticsOverviewDto>
{
    public async Task<AnalyticsOverviewDto> Handle(
        GetAnalyticsOverviewQuery request,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var trendDays = Math.Clamp(request.TrendDays, 7, 90);
        var trendStartDate = now.Date.AddDays(-(trendDays - 1));
        var expiryCutoff = now.AddDays(30);

        // Tenant-filtered lightweight projections (AsNoTracking)
        var docSnapshots = await dbContext.IssuedDocuments
            .AsNoTracking()
            .Select(d => new
            {
                d.Id,
                d.DocumentCode,
                d.Title,
                d.RecipientName,
                d.Category,
                d.Status,
                d.ExpiresAtUtc
            })
            .ToListAsync(cancellationToken);

        var activeValid = 0;
        var expired = 0;
        var pending = 0;
        var revoked = 0;
        var expiringIn30 = 0;

        foreach (var d in docSnapshots)
        {
            switch (d.Status)
            {
                case DocumentStatus.PendingApproval:
                    pending++;
                    break;
                case DocumentStatus.Revoked:
                    revoked++;
                    break;
                case DocumentStatus.Issued:
                    if (d.ExpiresAtUtc.HasValue && d.ExpiresAtUtc.Value <= now)
                    {
                        expired++;
                    }
                    else
                    {
                        activeValid++;
                        if (d.ExpiresAtUtc.HasValue && d.ExpiresAtUtc.Value <= expiryCutoff)
                        {
                            expiringIn30++;
                        }
                    }

                    break;
            }
        }

        var categoryBreakdown = docSnapshots
            .GroupBy(d => d.Category.ToString())
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var expiringSoonList = docSnapshots
            .Where(d => d.Status == DocumentStatus.Issued && d.ExpiresAtUtc.HasValue && d.ExpiresAtUtc.Value > now && d.ExpiresAtUtc.Value <= expiryCutoff)
            .OrderBy(d => d.ExpiresAtUtc!.Value)
            .Take(8)
            .Select(d => new ExpiringDocumentItemDto(
                d.Id,
                d.DocumentCode,
                d.Title,
                d.RecipientName,
                d.Category.ToString(),
                d.ExpiresAtUtc!.Value,
                (int)Math.Ceiling((d.ExpiresAtUtc.Value - now).TotalDays)))
            .ToList();

        var recentLogs = await dbContext.VerificationLogs
            .AsNoTracking()
            .Where(v => v.VerifiedAtUtc >= trendStartDate)
            .Select(v => new
            {
                v.IssuedDocumentId,
                v.VerifiedAtUtc,
                v.IsBotSuspected
            })
            .ToListAsync(cancellationToken);

        var humanLast30 = recentLogs.LongCount(v => !v.IsBotSuspected);
        var botLast30 = recentLogs.LongCount(v => v.IsBotSuspected);

        var logsByDay = recentLogs
            .GroupBy(v => v.VerifiedAtUtc.Date)
            .ToDictionary(
                g => g.Key,
                g => (Human: g.Count(x => !x.IsBotSuspected), Bot: g.Count(x => x.IsBotSuspected)));

        var trend = new List<DailyScanTrendPointDto>(trendDays);
        for (var i = 0; i < trendDays; i++)
        {
            var day = trendStartDate.AddDays(i);
            var counts = logsByDay.TryGetValue(day, out var c) ? c : (Human: 0, Bot: 0);
            trend.Add(new DailyScanTrendPointDto(day.ToString("yyyy-MM-dd"), counts.Human, counts.Bot));
        }

        var docMap = docSnapshots.ToDictionary(d => d.Id);
        var topVerified = recentLogs
            .Where(v => !v.IsBotSuspected && v.IssuedDocumentId.HasValue && docMap.ContainsKey(v.IssuedDocumentId.Value))
            .GroupBy(v => v.IssuedDocumentId!.Value)
            .OrderByDescending(g => g.Count())
            .Take(5)
            .Select(g =>
            {
                var doc = docMap[g.Key];
                return new TopVerifiedDocumentDto(doc.Id, doc.DocumentCode, doc.Title, doc.RecipientName, g.Count());
            })
            .ToList();

        var recentAudits = await dbContext.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAtUtc)
            .Take(10)
            .Select(a => new RecentAuditItemDto(a.Id, a.Action, a.EntityType, a.EntityId, a.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new AnalyticsOverviewDto(
            Kpis: new AnalyticsKpiDto(
                TotalDocuments: docSnapshots.Count,
                ActiveValidDocuments: activeValid,
                PendingApprovalDocuments: pending,
                RevokedDocuments: revoked,
                ExpiredDocuments: expired,
                ExpiringWithin30Days: expiringIn30,
                HumanScansLast30Days: humanLast30,
                BotScansLast30Days: botLast30),
            CategoryBreakdown: categoryBreakdown,
            DailyScanTrend: trend,
            TopVerifiedDocuments: topVerified,
            ExpiringSoonDocuments: expiringSoonList,
            RecentAuditFeed: recentAudits);
    }
}
