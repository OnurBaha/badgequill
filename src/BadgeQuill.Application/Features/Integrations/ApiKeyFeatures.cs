using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Integrations;

public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    string[] Scopes,
    DateTime? LastUsedAtUtc,
    DateTime? ExpiresAtUtc,
    bool IsRevoked,
    DateTime CreatedAtUtc);

public sealed record CreatedApiKeyResponse(
    ApiKeyDto ApiKey,
    string PlainTextKey);

public sealed record GetApiKeysQuery : IRequest<IReadOnlyList<ApiKeyDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GetApiKeysQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetApiKeysQuery, IReadOnlyList<ApiKeyDto>>
{
    public async Task<IReadOnlyList<ApiKeyDto>> Handle(GetApiKeysQuery request, CancellationToken cancellationToken)
    {
        var keys = await dbContext.ApiKeys
            .AsNoTracking()
            .OrderByDescending(k => k.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return keys.Select(MapDto).ToList();
    }

    internal static ApiKeyDto MapDto(ApiKey key) => new(
        key.Id,
        key.Name,
        key.KeyPrefix,
        key.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries),
        key.LastUsedAtUtc,
        key.ExpiresAtUtc,
        key.IsRevoked,
        key.CreatedAtUtc);
}

public sealed record CreateApiKeyCommand(
    string Name,
    string[] Scopes,
    DateTime? ExpiresAtUtc = null,
    string? ClientIp = null) : IRequest<CreatedApiKeyResponse>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateApiKeyCommandValidator : AbstractValidator<CreateApiKeyCommand>
{
    public CreateApiKeyCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(150);
        RuleFor(x => x.Scopes)
            .NotEmpty()
            .Must(scopes => scopes.All(s => ApiKeyScopes.All.Contains(s)))
            .WithMessage($"Allowed scopes are: {string.Join(", ", ApiKeyScopes.All)}.");
    }
}

public sealed class CreateApiKeyCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<CreateApiKeyCommand, CreatedApiKeyResponse>
{
    public async Task<CreatedApiKeyResponse> Handle(CreateApiKeyCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;

        DateTime? expiresAt = request.ExpiresAtUtc.HasValue
            ? DateTimePrecision.TruncateToMicroseconds(request.ExpiresAtUtc.Value)
            : null;

        if (expiresAt.HasValue && expiresAt.Value <= now)
        {
            throw new ValidationAppException(nameof(request.ExpiresAtUtc), "API key expiration must be in the future.");
        }

        var prefixCode = string.IsNullOrWhiteSpace(brandOptions.Value.CodePrefix)
            ? "bq"
            : brandOptions.Value.CodePrefix.Trim().ToLowerInvariant();

        var randomIdentifier = CryptoTokenHelper.GenerateOpaqueToken(6).Replace("-", "").Replace("_", "");
        if (randomIdentifier.Length > 8)
        {
            randomIdentifier = randomIdentifier[..8];
        }

        var keyPrefix = $"{prefixCode}_live_{randomIdentifier}";
        if (keyPrefix.Length > 16)
        {
            keyPrefix = keyPrefix[..16];
        }

        var secretPart = CryptoTokenHelper.GenerateOpaqueToken(32);
        var plainTextKey = $"{keyPrefix}_{secretPart}";
        var keyHash = CryptoTokenHelper.ComputeSha256Hex(plainTextKey);

        var normalizedScopes = string.Join(' ', request.Scopes.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal));

        var entity = new ApiKey
        {
            OrganizationId = orgId,
            Name = TextNormalizer.NormalizeUnicode(request.Name),
            KeyPrefix = keyPrefix,
            KeyHash = keyHash,
            Scopes = normalizedScopes,
            ExpiresAtUtc = expiresAt,
            IsRevoked = false
        };

        dbContext.ApiKeys.Add(entity);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "ApiKeyCreated",
            EntityType = nameof(ApiKey),
            EntityId = entity.Id.ToString(),
            DetailsJson = $$"""{"keyPrefix":"{{keyPrefix}}","scopes":"{{normalizedScopes}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new CreatedApiKeyResponse(GetApiKeysQueryHandler.MapDto(entity), plainTextKey);
    }
}

public sealed record RevokeApiKeyCommand(Guid ApiKeyId, string? ClientIp = null)
    : IRequest<ApiKeyDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class RevokeApiKeyCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService)
    : IRequestHandler<RevokeApiKeyCommand, ApiKeyDto>
{
    public async Task<ApiKeyDto> Handle(RevokeApiKeyCommand request, CancellationToken cancellationToken)
    {
        var key = await dbContext.ApiKeys
            .FirstOrDefaultAsync(k => k.Id == request.ApiKeyId, cancellationToken)
            ?? throw new NotFoundAppException("API key not found.");

        key.IsRevoked = true;

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = key.OrganizationId,
            UserId = tenantContext.UserId,
            Action = "ApiKeyRevoked",
            EntityType = nameof(ApiKey),
            EntityId = key.Id.ToString(),
            DetailsJson = $$"""{"keyPrefix":"{{key.KeyPrefix}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return GetApiKeysQueryHandler.MapDto(key);
    }
}

public sealed record DeleteApiKeyCommand(Guid ApiKeyId) : IRequest<Unit>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class DeleteApiKeyCommandHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<DeleteApiKeyCommand, Unit>
{
    public async Task<Unit> Handle(DeleteApiKeyCommand request, CancellationToken cancellationToken)
    {
        var key = await dbContext.ApiKeys
            .FirstOrDefaultAsync(k => k.Id == request.ApiKeyId, cancellationToken)
            ?? throw new NotFoundAppException("API key not found.");

        key.IsRevoked = true;
        key.DeletedAtUtc = dateTimeProvider.UtcNowMicrosecondPrecision;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
