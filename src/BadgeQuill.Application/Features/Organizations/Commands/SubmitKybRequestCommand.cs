using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Organizations.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Validation;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Commands;

public sealed record SubmitKybRequestCommand(
    string LegalEntityName,
    string TaxNumber,
    string TaxOffice,
    string? MersisNumber,
    Stream TaxCertificateStream,
    string TaxCertificateFileName,
    Stream? AuthorizationLetterStream = null,
    string? AuthorizationLetterFileName = null,
    string? ClientIp = null) : IRequest<KybRequestDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class SubmitKybRequestCommandValidator : AbstractValidator<SubmitKybRequestCommand>
{
    public SubmitKybRequestCommandValidator()
    {
        RuleFor(x => x.LegalEntityName).NotEmpty().MinimumLength(3).MaximumLength(300);

        RuleFor(x => x.TaxNumber)
            .NotEmpty()
            .Must(TurkishVknValidator.IsValid)
            .WithMessage("Tax number must be a valid 10-digit Turkish VKN passing checksum verification.");

        RuleFor(x => x.TaxOffice).NotEmpty().MinimumLength(2).MaximumLength(150);

        RuleFor(x => x.MersisNumber)
            .Matches("^[0-9]{16}$")
            .When(x => !string.IsNullOrWhiteSpace(x.MersisNumber))
            .WithMessage("MERSİS number must be 16 digits.");

        RuleFor(x => x.TaxCertificateStream).NotNull();
        RuleFor(x => x.TaxCertificateFileName).NotEmpty();
    }
}

public sealed class SubmitKybRequestCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IPrivateFileStorageService fileStorageService,
    IIpHashService ipHashService)
    : IRequestHandler<SubmitKybRequestCommand, KybRequestDto>
{
    public async Task<KybRequestDto> Handle(
        SubmitKybRequestCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        if (org.TrustTier == TrustTier.Unverified)
        {
            throw new BusinessRuleAppException(
                "Complete Tier 1 domain verification (DNS TXT + corporate email OTP) before submitting official KYB documents.",
                "tier1_verification_required");
        }

        if (org.TrustTier == TrustTier.OfficiallyVerified)
        {
            throw new ConflictAppException(
                "This organization is already officially verified.",
                "already_officially_verified");
        }

        var hasPendingRequest = await dbContext.KybVerificationRequests
            .AsNoTracking()
            .AnyAsync(k => k.Status == KybStatus.PendingReview, cancellationToken);

        if (hasPendingRequest)
        {
            throw new ConflictAppException(
                "A KYB verification request is already pending review for this organization.",
                "kyb_request_already_pending");
        }

        var taxCertStored = await fileStorageService.SavePrivateKybFileAsync(
            orgId,
            "tax-certificate",
            request.TaxCertificateFileName,
            request.TaxCertificateStream,
            cancellationToken);

        string? authLetterPath = null;
        if (request.AuthorizationLetterStream is not null && !string.IsNullOrWhiteSpace(request.AuthorizationLetterFileName))
        {
            var authLetterStored = await fileStorageService.SavePrivateKybFileAsync(
                orgId,
                "authorization-letter",
                request.AuthorizationLetterFileName,
                request.AuthorizationLetterStream,
                cancellationToken);
            authLetterPath = authLetterStored.StorageKey;
        }

        var kyb = new KybVerificationRequest
        {
            OrganizationId = orgId,
            SubmittedByUserId = userId,
            LegalEntityName = TextNormalizer.NormalizeUnicode(request.LegalEntityName),
            TaxNumber = request.TaxNumber.Trim(),
            TaxOffice = TextNormalizer.NormalizeUnicode(request.TaxOffice),
            MersisNumber = string.IsNullOrWhiteSpace(request.MersisNumber) ? null : request.MersisNumber.Trim(),
            TaxCertificateFilePath = taxCertStored.StorageKey,
            AuthorizationLetterFilePath = authLetterPath,
            Status = KybStatus.PendingReview
        };

        dbContext.KybVerificationRequests.Add(kyb);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "KybSubmitted",
            EntityType = nameof(KybVerificationRequest),
            EntityId = kyb.Id.ToString(),
            DetailsJson = $$"""{"taxNumber":"{{kyb.TaxNumber}}"}""",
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
            HasTaxCertificate: true,
            HasAuthorizationLetter: !string.IsNullOrWhiteSpace(kyb.AuthorizationLetterFilePath),
            kyb.Status.ToString(),
            kyb.ReviewNote,
            kyb.ReviewedAtUtc,
            kyb.CreatedAtUtc);
    }
}
