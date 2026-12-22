using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.FraudReports;

public sealed record FraudReportDto(
    Guid Id,
    Guid? IssuedDocumentId,
    Guid? OrganizationId,
    string AttemptedCode,
    string ReasonCategory,
    string Details,
    string? ReporterEmail,
    string Status,
    DateTime? ReviewedAtUtc,
    string? ResolutionNote,
    DateTime CreatedAtUtc);

public sealed record SecurityAlertsOverviewDto(
    int OpenFraudReportsCount,
    int NotFoundAttemptsLast24Hours,
    int SuspiciousIpBurstsLast24Hours,
    bool HasActiveAnomalyAlert,
    DateTime EvaluatedAtUtc);

// 1. Public anonymous fraud report submission
public sealed record SubmitFraudReportCommand(
    string AttemptedCode,
    string ReasonCategory,
    string Details,
    string? ReporterEmail = null,
    string? ClientIp = null) : IRequest<FraudReportDto>;

public sealed class SubmitFraudReportCommandValidator : AbstractValidator<SubmitFraudReportCommand>
{
    public SubmitFraudReportCommandValidator()
    {
        RuleFor(x => x.AttemptedCode).NotEmpty().MaximumLength(64);
        RuleFor(x => x.ReasonCategory).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Details).NotEmpty().MinimumLength(10).MaximumLength(1000);
        RuleFor(x => x.ReporterEmail)
            .EmailAddress()
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.ReporterEmail));
    }
}

public sealed class SubmitFraudReportCommandHandler(
    IApplicationDbContext dbContext,
    IIpHashService ipHashService)
    : IRequestHandler<SubmitFraudReportCommand, FraudReportDto>
{
    public async Task<FraudReportDto> Handle(SubmitFraudReportCommand request, CancellationToken cancellationToken)
    {
        var normalizedCode = request.AttemptedCode.Trim().ToUpperInvariant();

        var matchedDoc = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Where(d => d.DocumentCode == normalizedCode)
            .Select(d => new { d.Id, d.OrganizationId })
            .FirstOrDefaultAsync(cancellationToken);

        var report = new FraudReport
        {
            IssuedDocumentId = matchedDoc?.Id,
            OrganizationId = matchedDoc?.OrganizationId,
            AttemptedCode = normalizedCode,
            ReasonCategory = request.ReasonCategory.Trim(),
            Details = request.Details.Trim(),
            ReporterEmail = string.IsNullOrWhiteSpace(request.ReporterEmail) ? null : request.ReporterEmail.Trim(),
            ReporterIpHmac = ipHashService.HashIpAddress(request.ClientIp),
            Status = FraudReportStatus.Open
        };

        dbContext.FraudReports.Add(report);
        await dbContext.SaveChangesAsync(cancellationToken);

        return MapDto(report);
    }

    internal static FraudReportDto MapDto(FraudReport r) => new(
        r.Id,
        r.IssuedDocumentId,
        r.OrganizationId,
        r.AttemptedCode,
        r.ReasonCategory,
        r.Details,
        r.ReporterEmail,
        r.Status.ToString(),
        r.ReviewedAtUtc,
        r.ResolutionNote,
        r.CreatedAtUtc);
}

// 2. Tenant-scoped Fraud Report Queue
public sealed record GetFraudReportsQuery(FraudReportStatus? Status = null, int Page = 1, int PageSize = 25)
    : IRequest<IReadOnlyList<FraudReportDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.PlatformAdmin];
}

public sealed class GetFraudReportsQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetFraudReportsQuery, IReadOnlyList<FraudReportDto>>
{
    public async Task<IReadOnlyList<FraudReportDto>> Handle(
        GetFraudReportsQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.FraudReports.AsNoTracking();
        if (request.Status.HasValue)
        {
            query = query.Where(r => r.Status == request.Status.Value);
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var list = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return list.Select(SubmitFraudReportCommandHandler.MapDto).ToList();
    }
}

// 3. Resolve Fraud Report
public sealed record ResolveFraudReportCommand(
    Guid FraudReportId,
    FraudReportStatus NewStatus,
    string? ResolutionNote,
    string? ClientIp = null) : IRequest<FraudReportDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.PlatformAdmin];
}

public sealed class ResolveFraudReportCommandValidator : AbstractValidator<ResolveFraudReportCommand>
{
    public ResolveFraudReportCommandValidator()
    {
        RuleFor(x => x.NewStatus)
            .Must(s => s is FraudReportStatus.Reviewed or FraudReportStatus.Dismissed)
            .WithMessage("Status must be Reviewed or Dismissed.");
        RuleFor(x => x.ResolutionNote).MaximumLength(500);
    }
}

public sealed class ResolveFraudReportCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<ResolveFraudReportCommand, FraudReportDto>
{
    public async Task<FraudReportDto> Handle(ResolveFraudReportCommand request, CancellationToken cancellationToken)
    {
        var report = await dbContext.FraudReports
            .FirstOrDefaultAsync(r => r.Id == request.FraudReportId, cancellationToken)
            ?? throw new NotFoundAppException("Fraud report not found.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        report.Status = request.NewStatus;
        report.ReviewedByUserId = tenantContext.UserId;
        report.ReviewedAtUtc = now;
        report.ResolutionNote = string.IsNullOrWhiteSpace(request.ResolutionNote) ? null : request.ResolutionNote.Trim();

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = report.OrganizationId ?? tenantContext.OrganizationId,
            UserId = tenantContext.UserId,
            Action = $"FraudReport{request.NewStatus}",
            EntityType = nameof(FraudReport),
            EntityId = report.Id.ToString(),
            DetailsJson = $$"""{"attemptedCode":"{{report.AttemptedCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return SubmitFraudReportCommandHandler.MapDto(report);
    }
}

// 4. Organization Security & Code-Guessing Anomaly Alerts
public sealed record GetSecurityAlertsQuery : IRequest<SecurityAlertsOverviewDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class GetSecurityAlertsQueryHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<GetSecurityAlertsQuery, SecurityAlertsOverviewDto>
{
    public async Task<SecurityAlertsOverviewDto> Handle(
        GetSecurityAlertsQuery request,
        CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var windowStart = now.AddHours(-24);

        var openFraudCount = await dbContext.FraudReports
            .AsNoTracking()
            .CountAsync(r => r.Status == FraudReportStatus.Open, cancellationToken);

        // Code-guessing probes hit null-org VerificationLogs with NotFound status
        var recentNotFoundLogs = await dbContext.VerificationLogs
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Where(l => l.ResultStatus == VerificationResultStatus.NotFound && l.VerifiedAtUtc >= windowStart)
            .Select(l => l.VerifierIpHmac)
            .ToListAsync(cancellationToken);

        var suspiciousIpBursts = recentNotFoundLogs
            .Where(ip => !string.IsNullOrWhiteSpace(ip))
            .GroupBy(ip => ip!, StringComparer.Ordinal)
            .Count(g => g.Count() >= 10);

        var hasAlert = openFraudCount > 0 || suspiciousIpBursts > 0;

        return new SecurityAlertsOverviewDto(
            openFraudCount,
            recentNotFoundLogs.Count,
            suspiciousIpBursts,
            hasAlert,
            now);
    }
}
