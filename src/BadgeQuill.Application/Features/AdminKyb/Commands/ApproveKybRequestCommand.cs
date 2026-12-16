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

public sealed record ApproveKybRequestCommand(
    Guid KybRequestId,
    string? ReviewNote = null,
    string? ClientIp = null) : IRequest<KybRequestDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.PlatformAdmin];
}

public sealed class ApproveKybRequestCommandValidator : AbstractValidator<ApproveKybRequestCommand>
{
    public ApproveKybRequestCommandValidator()
    {
        RuleFor(x => x.KybRequestId).NotEmpty();
        RuleFor(x => x.ReviewNote).MaximumLength(1000).When(x => x.ReviewNote is not null);
    }
}

public sealed class ApproveKybRequestCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<ApproveKybRequestCommand, KybRequestDto>
{
    public async Task<KybRequestDto> Handle(
        ApproveKybRequestCommand request,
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
                $"Only pending KYB requests can be approved (current status: {kyb.Status}).",
                "kyb_not_pending");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        kyb.Status = KybStatus.Approved;
        kyb.ReviewedByAdminId = adminUserId;
        kyb.ReviewNote = string.IsNullOrWhiteSpace(request.ReviewNote)
            ? null
            : TextNormalizer.NormalizeUnicode(request.ReviewNote);
        kyb.ReviewedAtUtc = now;

        var org = kyb.Organization;
        org.LegalEntityName = kyb.LegalEntityName;
        org.TaxNumber = kyb.TaxNumber;
        org.MersisNumber = kyb.MersisNumber;
        org.TrustTier = TrustTier.OfficiallyVerified;
        org.OfficiallyVerifiedAtUtc = now;
        cryptoService.EnsureOrganizationSigningKey(org);

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = org.Id,
            UserId = adminUserId,
            Action = "KybApproved",
            EntityType = nameof(KybVerificationRequest),
            EntityId = kyb.Id.ToString(),
            DetailsJson = $$"""{"taxNumber":"{{kyb.TaxNumber}}","trustTier":"OfficiallyVerified"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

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
