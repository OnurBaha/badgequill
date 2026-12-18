using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Signers;

public sealed record SignerDto(
    Guid Id,
    string FullName,
    string Title,
    string? SignatureImagePath,
    bool IsDefault,
    DateTime CreatedAtUtc);

public sealed record GetSignersQuery : IRequest<IReadOnlyList<SignerDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetSignersQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetSignersQuery, IReadOnlyList<SignerDto>>
{
    public async Task<IReadOnlyList<SignerDto>> Handle(GetSignersQuery request, CancellationToken cancellationToken)
    {
        return await dbContext.OrganizationSigners
            .AsNoTracking()
            .OrderByDescending(s => s.IsDefault)
            .ThenBy(s => s.FullName)
            .Select(s => new SignerDto(s.Id, s.FullName, s.Title, s.SignatureImagePath, s.IsDefault, s.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}

public sealed record CreateSignerCommand(string FullName, string Title, bool IsDefault)
    : IRequest<SignerDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateSignerCommandValidator : AbstractValidator<CreateSignerCommand>
{
    public CreateSignerCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Title).NotEmpty().MinimumLength(2).MaximumLength(200);
    }
}

public sealed class CreateSignerCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext)
    : IRequestHandler<CreateSignerCommand, SignerDto>
{
    public async Task<SignerDto> Handle(CreateSignerCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        if (request.IsDefault)
        {
            var existingDefaults = await dbContext.OrganizationSigners
                .Where(s => s.IsDefault)
                .ToListAsync(cancellationToken);

            foreach (var existing in existingDefaults)
            {
                existing.IsDefault = false;
            }
        }

        var signer = new OrganizationSigner
        {
            OrganizationId = orgId,
            FullName = TextNormalizer.NormalizeUnicode(request.FullName),
            Title = TextNormalizer.NormalizeUnicode(request.Title),
            IsDefault = request.IsDefault
        };

        dbContext.OrganizationSigners.Add(signer);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SignerDto(signer.Id, signer.FullName, signer.Title, signer.SignatureImagePath, signer.IsDefault, signer.CreatedAtUtc);
    }
}

public sealed record UpdateSignerCommand(Guid SignerId, string FullName, string Title, bool IsDefault)
    : IRequest<SignerDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UpdateSignerCommandValidator : AbstractValidator<UpdateSignerCommand>
{
    public UpdateSignerCommandValidator()
    {
        RuleFor(x => x.SignerId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Title).NotEmpty().MinimumLength(2).MaximumLength(200);
    }
}

public sealed class UpdateSignerCommandHandler(IApplicationDbContext dbContext)
    : IRequestHandler<UpdateSignerCommand, SignerDto>
{
    public async Task<SignerDto> Handle(UpdateSignerCommand request, CancellationToken cancellationToken)
    {
        var signer = await dbContext.OrganizationSigners
            .FirstOrDefaultAsync(s => s.Id == request.SignerId, cancellationToken)
            ?? throw new NotFoundAppException("Signer not found.");

        if (request.IsDefault && !signer.IsDefault)
        {
            var others = await dbContext.OrganizationSigners
                .Where(s => s.Id != signer.Id && s.IsDefault)
                .ToListAsync(cancellationToken);
            foreach (var other in others)
            {
                other.IsDefault = false;
            }
        }

        signer.FullName = TextNormalizer.NormalizeUnicode(request.FullName);
        signer.Title = TextNormalizer.NormalizeUnicode(request.Title);
        signer.IsDefault = request.IsDefault;

        await dbContext.SaveChangesAsync(cancellationToken);

        return new SignerDto(signer.Id, signer.FullName, signer.Title, signer.SignatureImagePath, signer.IsDefault, signer.CreatedAtUtc);
    }
}

public sealed record UploadSignerSignatureCommand(Guid SignerId, Stream FileStream, string FileName)
    : IRequest<SignerDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UploadSignerSignatureCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IBrandAssetStorageService assetStorage)
    : IRequestHandler<UploadSignerSignatureCommand, SignerDto>
{
    public async Task<SignerDto> Handle(UploadSignerSignatureCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var signer = await dbContext.OrganizationSigners
            .FirstOrDefaultAsync(s => s.Id == request.SignerId, cancellationToken)
            ?? throw new NotFoundAppException("Signer not found.");

        // Content-addressed SHA-256 storage guarantees replacing a signature never alters historical PDFs
        var stored = await assetStorage.SaveImageAssetAsync(
            orgId,
            "signatures",
            request.FileName,
            request.FileStream,
            cancellationToken);

        signer.SignatureImagePath = stored.StorageKey;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SignerDto(signer.Id, signer.FullName, signer.Title, signer.SignatureImagePath, signer.IsDefault, signer.CreatedAtUtc);
    }
}

public sealed record DeleteSignerCommand(Guid SignerId) : IRequest<Unit>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class DeleteSignerCommandHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<DeleteSignerCommand, Unit>
{
    public async Task<Unit> Handle(DeleteSignerCommand request, CancellationToken cancellationToken)
    {
        var signer = await dbContext.OrganizationSigners
            .FirstOrDefaultAsync(s => s.Id == request.SignerId, cancellationToken)
            ?? throw new NotFoundAppException("Signer not found.");

        signer.DeletedAtUtc = dateTimeProvider.UtcNowMicrosecondPrecision;
        signer.IsDefault = false;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}
