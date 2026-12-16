using System.Text.Json;
using System.Text.RegularExpressions;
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

namespace BadgeQuill.Application.Features.Organizations.Commands;

public sealed record UpdateOrganizationProfileCommand(
    string Name,
    string? LegalEntityName,
    string? WebsiteDomain,
    string PrimaryColor,
    bool RequireApprovalWorkflow,
    bool EnablePublicDirectory,
    int[]? RenewalReminderDays,
    string? ClientIp = null) : IRequest<OrganizationProfileDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed partial class UpdateOrganizationProfileCommandValidator
    : AbstractValidator<UpdateOrganizationProfileCommand>
{
    public UpdateOrganizationProfileCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.LegalEntityName).MaximumLength(300).When(x => x.LegalEntityName is not null);
        RuleFor(x => x.WebsiteDomain).MaximumLength(255).When(x => !string.IsNullOrWhiteSpace(x.WebsiteDomain));
        RuleFor(x => x.PrimaryColor)
            .NotEmpty()
            .Matches(HexColorRegex())
            .WithMessage("PrimaryColor must be a valid hex color (e.g. #0F172A).");

        RuleFor(x => x.RenewalReminderDays)
            .Must(days => days is null || (days.Length <= 5 && days.All(d => d is >= 1 and <= 365)))
            .WithMessage("Renewal reminder days must contain up to 5 values between 1 and 365.");
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled)]
    private static partial Regex HexColorRegex();
}

public sealed class UpdateOrganizationProfileCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService)
    : IRequestHandler<UpdateOrganizationProfileCommand, OrganizationProfileDto>
{
    public async Task<OrganizationProfileDto> Handle(
        UpdateOrganizationProfileCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var normalizedNewDomain = string.IsNullOrWhiteSpace(request.WebsiteDomain)
            ? null
            : TextNormalizer.NormalizeDomain(request.WebsiteDomain);

        // If the website domain changed, reset domain verification state so ownership must be re-proven
        if (!string.Equals(org.WebsiteDomain, normalizedNewDomain, StringComparison.OrdinalIgnoreCase))
        {
            if (normalizedNewDomain is not null)
            {
                var claimedByAnother = await dbContext.Organizations
                    .AsNoTracking()
                    .AnyAsync(o =>
                        o.Id != orgId &&
                        o.WebsiteDomain == normalizedNewDomain &&
                        o.DnsVerifiedAtUtc != null,
                        cancellationToken);

                if (claimedByAnother)
                {
                    throw new ConflictAppException(
                        "This domain is already verified by another organization.",
                        "domain_already_claimed");
                }
            }

            org.WebsiteDomain = normalizedNewDomain;
            org.DnsVerificationToken = null;
            org.DnsVerifiedAtUtc = null;
            org.DomainEmailVerifiedAtUtc = null;
            if (org.TrustTier == TrustTier.DomainVerified)
            {
                org.TrustTier = TrustTier.Unverified;
            }
        }

        org.Name = request.Name;
        org.LegalEntityName = string.IsNullOrWhiteSpace(request.LegalEntityName)
            ? null
            : TextNormalizer.NormalizeUnicode(request.LegalEntityName);
        org.PrimaryColor = request.PrimaryColor.ToUpperInvariant();
        org.RequireApprovalWorkflow = request.RequireApprovalWorkflow;
        org.EnablePublicDirectory = request.EnablePublicDirectory;

        if (request.RenewalReminderDays is not null)
        {
            var orderedDays = request.RenewalReminderDays.Distinct().OrderByDescending(d => d).ToArray();
            org.RenewalReminderDaysJson = JsonSerializer.Serialize(orderedDays);
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "OrganizationProfileUpdated",
            EntityType = nameof(Domain.Entities.Organization),
            EntityId = orgId.ToString(),
            DetailsJson = """{"updated":true}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        var fingerprint = !string.IsNullOrWhiteSpace(org.Ed25519PublicKeyPem)
            ? cryptoService.ComputePublicKeyFingerprint(org.Ed25519PublicKeyPem)
            : null;

        return new OrganizationProfileDto(
            org.Id,
            org.Name,
            org.Slug,
            org.LegalEntityName,
            org.TaxNumber,
            org.MersisNumber,
            org.WebsiteDomain,
            org.LogoPath,
            org.PrimaryColor,
            org.TrustTier.ToString(),
            org.DnsVerificationToken,
            org.DnsVerifiedAtUtc,
            org.DomainEmailVerifiedAtUtc,
            org.OfficiallyVerifiedAtUtc,
            org.RequireApprovalWorkflow,
            org.EnablePublicDirectory,
            org.RenewalReminderDaysJson,
            org.ActiveSigningKeyId,
            fingerprint,
            !string.IsNullOrWhiteSpace(org.Ed25519PublicKeyPem));
    }
}
