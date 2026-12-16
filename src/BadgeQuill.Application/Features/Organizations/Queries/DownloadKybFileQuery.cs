using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Queries;

public sealed record DownloadKybFileQuery(Guid KybRequestId, string FileType)
    : IRequest<RetrievedPrivateFile>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.PlatformAdmin];
}

public sealed class DownloadKybFileQueryHandler(
    IApplicationDbContext dbContext,
    IPrivateFileStorageService fileStorageService)
    : IRequestHandler<DownloadKybFileQuery, RetrievedPrivateFile>
{
    public async Task<RetrievedPrivateFile> Handle(
        DownloadKybFileQuery request,
        CancellationToken cancellationToken)
    {
        // Named Tenant query filter automatically restricts OrgAdmin to their own organization,
        // while PlatformAdmin can access all KYB requests for compliance review.
        var kyb = await dbContext.KybVerificationRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(k => k.Id == request.KybRequestId, cancellationToken)
            ?? throw new NotFoundAppException("KYB verification request not found.");

        var normalizedType = request.FileType.Trim().ToLowerInvariant();
        var (storageKey, downloadName) = normalizedType switch
        {
            "tax-certificate" => (kyb.TaxCertificateFilePath, $"tax-certificate-{kyb.TaxNumber}"),
            "authorization-letter" => (kyb.AuthorizationLetterFilePath, $"authorization-letter-{kyb.TaxNumber}"),
            _ => throw new ValidationAppException(nameof(request.FileType), "Allowed file types are 'tax-certificate' and 'authorization-letter'.")
        };

        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new NotFoundAppException("Requested KYB file was not uploaded.");
        }

        return await fileStorageService.OpenPrivateFileAsync(storageKey, downloadName, cancellationToken);
    }
}
