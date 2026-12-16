using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.AdminKyb.Commands;

public sealed record RejectKybRequestCommand(
    Guid KybRequestId,
    string ReviewNote,
    string? ClientIp = null) : IRequest<KybRequestDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.PlatformAdmin];
}

public sealed class RejectKybRequestCommandValidator : AbstractValidator<RejectKybRequestCommand>
{
    public RejectKybRequestCommandValidator()
    {
        RuleFor(x => x.KybRequestId).NotEmpty();
        RuleFor(x => x.ReviewNote).NotEmpty().MinimumLength(5).MaximumLength(1000);
    }
}

public sealed class RejectKybRequestCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<RejectKybRequestCommand, KybRequestDto>
{
    public async Task<KybRequestDto> Handle(
        RejectKybRequestCommand request,
        CancellationToken cancellationToken)
    {
        var adminUserId = tenantContext.UserId!.Value;

        var kyb = await dbContext.KybVerificationRequests
            .Include(k => k.Organization)
            .FirstOrDefaultAsync(k => k.Id == request.KybRequestId, cancellationToken)
            ?? throw new NotFoundAppException("KYB verification request not found.");

        if (kyb.Status != KybStatus.PendingReview)
        {
            throw new ConflictAppException(
                $"Only pending KYB requests can be rejected (current status: {kyb.Status}).",
                "kyb_not_pending");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        kyb.Status = KybStatus.Rejected;
        kyb.ReviewedByAdminId = adminUserId;
        kyb.ReviewNote = TextNormalizer.NormalizeUnicode(request.ReviewNote);
        kyb.ReviewedAtUtc = now;

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = kyb.OrganizationId,
            UserId = adminUserId,
            Action = "KybRejected",
            EntityType = nameof(KybVerificationRequest),
            EntityId = kyb.Id.ToString(),
            DetailsJson = """{"status":"Rejected"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var org = kyb.Organization;
        return new KybRequestDto(
            kyb.Id,
            org.Id,
            org.Name,
            org.Slug,
            org.WebsiteDomain,
            kyb.LegalEntityName,
            kyb.TaxNumber,
            kyb.TaxOffice,
            kyb.MersisNumber,
            !string.IsNullOrEmpty(kyb.TaxCertificateFilePath),
            !string.IsNullOrEmpty(kyb.AuthorizationLetterFilePath),
            kyb.Status.ToString(),
            kyb.ReviewNote,
            kyb.ReviewedAtUtc,
            kyb.CreatedAtUtc);
    }
}
