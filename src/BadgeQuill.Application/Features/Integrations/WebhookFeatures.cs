using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Integrations;

public sealed record WebhookEndpointDto(
    Guid Id,
    string Url,
    string[] SubscribedEvents,
    bool IsActive,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record CreatedWebhookEndpointResponse(
    WebhookEndpointDto Endpoint,
    string SigningSecret);

public sealed record WebhookDeliveryDto(
    Guid Id,
    Guid WebhookEndpointId,
    string EventType,
    int AttemptCount,
    string Status,
    int? ResponseStatusCode,
    string? LastError,
    DateTime? AttemptedAtUtc,
    DateTime? NextRetryAtUtc,
    DateTime CreatedAtUtc);

public sealed record GetWebhookEndpointsQuery : IRequest<IReadOnlyList<WebhookEndpointDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GetWebhookEndpointsQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetWebhookEndpointsQuery, IReadOnlyList<WebhookEndpointDto>>
{
    public async Task<IReadOnlyList<WebhookEndpointDto>> Handle(
        GetWebhookEndpointsQuery request,
        CancellationToken cancellationToken)
    {
        var endpoints = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .OrderByDescending(e => e.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return endpoints.Select(MapDto).ToList();
    }

    internal static WebhookEndpointDto MapDto(WebhookEndpoint endpoint)
    {
        string[] events;
        try
        {
            events = JsonSerializer.Deserialize<string[]>(endpoint.SubscribedEventsJson) ?? [];
        }
        catch
        {
            events = [];
        }

        return new WebhookEndpointDto(
            endpoint.Id,
            endpoint.Url,
            events,
            endpoint.IsActive,
            endpoint.CreatedAtUtc,
            endpoint.UpdatedAtUtc);
    }
}

public sealed record CreateWebhookEndpointCommand(
    string Url,
    string[] SubscribedEvents,
    bool IsActive = true,
    string? ClientIp = null) : IRequest<CreatedWebhookEndpointResponse>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateWebhookEndpointCommandValidator : AbstractValidator<CreateWebhookEndpointCommand>
{
    public CreateWebhookEndpointCommandValidator()
    {
        RuleFor(x => x.Url).NotEmpty().MaximumLength(500);
        RuleFor(x => x.SubscribedEvents)
            .NotEmpty()
            .Must(events => events.All(e => e == "*" || WebhookEventTypes.All.Contains(e)))
            .WithMessage($"Allowed webhook events are: {string.Join(", ", WebhookEventTypes.All)}.");
    }
}

public sealed class CreateWebhookEndpointCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IWebhookUrlValidator urlValidator,
    ISecretProtector secretProtector,
    IIpHashService ipHashService)
    : IRequestHandler<CreateWebhookEndpointCommand, CreatedWebhookEndpointResponse>
{
    public async Task<CreatedWebhookEndpointResponse> Handle(
        CreateWebhookEndpointCommand request,
        CancellationToken cancellationToken)
    {
        var urlCheck = await urlValidator.ValidateAsync(request.Url, cancellationToken);
        if (!urlCheck.IsAllowed)
        {
            throw new ValidationAppException(nameof(request.Url), urlCheck.ErrorMessage ?? "Webhook URL failed SSRF validation.");
        }

        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;

        var endpointId = Guid.CreateVersion7();
        var plainSecret = $"whsec_{CryptoTokenHelper.GenerateOpaqueToken(32)}";
        var encryptedSecret = secretProtector.Protect(plainSecret, $"webhook-secret:{endpointId:N}");

        var distinctEvents = request.SubscribedEvents.Distinct(StringComparer.Ordinal).ToArray();

        var endpoint = new WebhookEndpoint
        {
            Id = endpointId,
            OrganizationId = orgId,
            Url = request.Url.Trim(),
            SigningSecretEncrypted = encryptedSecret,
            SubscribedEventsJson = JsonSerializer.Serialize(distinctEvents),
            IsActive = request.IsActive
        };

        dbContext.WebhookEndpoints.Add(endpoint);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = "WebhookEndpointCreated",
            EntityType = nameof(WebhookEndpoint),
            EntityId = endpoint.Id.ToString(),
            DetailsJson = $$"""{"url":"{{endpoint.Url}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new CreatedWebhookEndpointResponse(GetWebhookEndpointsQueryHandler.MapDto(endpoint), plainSecret);
    }
}

public sealed record UpdateWebhookEndpointCommand(
    Guid WebhookEndpointId,
    string Url,
    string[] SubscribedEvents,
    bool IsActive) : IRequest<WebhookEndpointDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UpdateWebhookEndpointCommandValidator : AbstractValidator<UpdateWebhookEndpointCommand>
{
    public UpdateWebhookEndpointCommandValidator()
    {
        RuleFor(x => x.WebhookEndpointId).NotEmpty();
        RuleFor(x => x.Url).NotEmpty().MaximumLength(500);
        RuleFor(x => x.SubscribedEvents)
            .NotEmpty()
            .Must(events => events.All(e => e == "*" || WebhookEventTypes.All.Contains(e)))
            .WithMessage($"Allowed webhook events are: {string.Join(", ", WebhookEventTypes.All)}.");
    }
}

public sealed class UpdateWebhookEndpointCommandHandler(
    IApplicationDbContext dbContext,
    IWebhookUrlValidator urlValidator)
    : IRequestHandler<UpdateWebhookEndpointCommand, WebhookEndpointDto>
{
    public async Task<WebhookEndpointDto> Handle(
        UpdateWebhookEndpointCommand request,
        CancellationToken cancellationToken)
    {
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == request.WebhookEndpointId, cancellationToken)
            ?? throw new NotFoundAppException("Webhook endpoint not found.");

        var urlCheck = await urlValidator.ValidateAsync(request.Url, cancellationToken);
        if (!urlCheck.IsAllowed)
        {
            throw new ValidationAppException(nameof(request.Url), urlCheck.ErrorMessage ?? "Webhook URL failed SSRF validation.");
        }

        endpoint.Url = request.Url.Trim();
        endpoint.SubscribedEventsJson = JsonSerializer.Serialize(request.SubscribedEvents.Distinct(StringComparer.Ordinal).ToArray());
        endpoint.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync(cancellationToken);
        return GetWebhookEndpointsQueryHandler.MapDto(endpoint);
    }
}

public sealed record DeleteWebhookEndpointCommand(Guid WebhookEndpointId) : IRequest<Unit>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class DeleteWebhookEndpointCommandHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<DeleteWebhookEndpointCommand, Unit>
{
    public async Task<Unit> Handle(DeleteWebhookEndpointCommand request, CancellationToken cancellationToken)
    {
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == request.WebhookEndpointId, cancellationToken)
            ?? throw new NotFoundAppException("Webhook endpoint not found.");

        endpoint.IsActive = false;
        endpoint.DeletedAtUtc = dateTimeProvider.UtcNowMicrosecondPrecision;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}

public sealed record TestWebhookEndpointCommand(Guid WebhookEndpointId)
    : IRequest<WebhookDeliveryDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class TestWebhookEndpointCommandHandler(
    IApplicationDbContext dbContext,
    IWebhookDispatcherProcessor dispatcher,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<TestWebhookEndpointCommand, WebhookDeliveryDto>
{
    public async Task<WebhookDeliveryDto> Handle(
        TestWebhookEndpointCommand request,
        CancellationToken cancellationToken)
    {
        var endpoint = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == request.WebhookEndpointId, cancellationToken)
            ?? throw new NotFoundAppException("Webhook endpoint not found.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var delivery = new WebhookDelivery
        {
            OrganizationId = endpoint.OrganizationId,
            WebhookEndpointId = endpoint.Id,
            EventType = WebhookEventTypes.WebhookTest,
            PayloadJson = JsonSerializer.Serialize(new
            {
                id = Guid.CreateVersion7(),
                @event = WebhookEventTypes.WebhookTest,
                organizationId = endpoint.OrganizationId,
                occurredAtUtc = now,
                data = new { message = "Test webhook event from BadgeQuill." }
            }),
            AttemptCount = 0,
            Status = WebhookDeliveryStatus.Pending,
            NextRetryAtUtc = now
        };

        dbContext.WebhookDeliveries.Add(delivery);
        await dbContext.SaveChangesAsync(cancellationToken);

        await dispatcher.DispatchSingleDeliveryAsync(delivery.Id, cancellationToken);

        var refreshed = await dbContext.WebhookDeliveries
            .AsNoTracking()
            .FirstAsync(d => d.Id == delivery.Id, cancellationToken);

        return new WebhookDeliveryDto(
            refreshed.Id,
            refreshed.WebhookEndpointId,
            refreshed.EventType,
            refreshed.AttemptCount,
            refreshed.Status.ToString(),
            refreshed.ResponseStatusCode,
            refreshed.LastError,
            refreshed.AttemptedAtUtc,
            refreshed.NextRetryAtUtc,
            refreshed.CreatedAtUtc);
    }
}

public sealed record GetWebhookDeliveriesQuery(Guid WebhookEndpointId, int Page = 1, int PageSize = 20)
    : IRequest<IReadOnlyList<WebhookDeliveryDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GetWebhookDeliveriesQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetWebhookDeliveriesQuery, IReadOnlyList<WebhookDeliveryDto>>
{
    public async Task<IReadOnlyList<WebhookDeliveryDto>> Handle(
        GetWebhookDeliveriesQuery request,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        return await dbContext.WebhookDeliveries
            .AsNoTracking()
            .Where(d => d.WebhookEndpointId == request.WebhookEndpointId)
            .OrderByDescending(d => d.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new WebhookDeliveryDto(
                d.Id,
                d.WebhookEndpointId,
                d.EventType,
                d.AttemptCount,
                d.Status.ToString(),
                d.ResponseStatusCode,
                d.LastError,
                d.AttemptedAtUtc,
                d.NextRetryAtUtc,
                d.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}
