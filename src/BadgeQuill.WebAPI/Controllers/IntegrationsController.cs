using BadgeQuill.Application.Features.Integrations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/integrations")]
[Authorize]
public sealed class IntegrationsController(ISender sender) : ControllerBase
{
    [HttpGet("api-keys")]
    [ProducesResponseType<IReadOnlyList<ApiKeyDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ApiKeyDto>>> GetApiKeysAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetApiKeysQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("api-keys")]
    [ProducesResponseType<CreatedApiKeyResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreatedApiKeyResponse>> CreateApiKeyAsync(
        [FromBody] CreateApiKeyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateApiKeyCommand(request.Name, request.Scopes, request.ExpiresAtUtc, GetClientIp()),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("api-keys/{id:guid}/revoke")]
    [ProducesResponseType<ApiKeyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiKeyDto>> RevokeApiKeyAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RevokeApiKeyCommand(id, GetClientIp()), cancellationToken);
        return Ok(result);
    }

    [HttpDelete("api-keys/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteApiKeyAsync(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteApiKeyCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpGet("webhooks")]
    [ProducesResponseType<IReadOnlyList<WebhookEndpointDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WebhookEndpointDto>>> GetWebhooksAsync(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetWebhookEndpointsQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("webhooks")]
    [ProducesResponseType<CreatedWebhookEndpointResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<CreatedWebhookEndpointResponse>> CreateWebhookAsync(
        [FromBody] CreateWebhookRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new CreateWebhookEndpointCommand(request.Url, request.SubscribedEvents, request.IsActive, GetClientIp()),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPut("webhooks/{id:guid}")]
    [ProducesResponseType<WebhookEndpointDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookEndpointDto>> UpdateWebhookAsync(
        Guid id,
        [FromBody] UpdateWebhookRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new UpdateWebhookEndpointCommand(id, request.Url, request.SubscribedEvents, request.IsActive),
            cancellationToken);

        return Ok(result);
    }

    [HttpDelete("webhooks/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteWebhookAsync(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteWebhookEndpointCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("webhooks/{id:guid}/test")]
    [ProducesResponseType<WebhookDeliveryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WebhookDeliveryDto>> TestWebhookAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new TestWebhookEndpointCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpGet("webhooks/{id:guid}/deliveries")]
    [ProducesResponseType<IReadOnlyList<WebhookDeliveryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WebhookDeliveryDto>>> GetDeliveriesAsync(
        Guid id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetWebhookDeliveriesQuery(id, page, pageSize), cancellationToken);
        return Ok(result);
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

public sealed record CreateApiKeyRequest(string Name, string[] Scopes, DateTime? ExpiresAtUtc);

public sealed record CreateWebhookRequest(string Url, string[] SubscribedEvents, bool IsActive = true);

public sealed record UpdateWebhookRequest(string Url, string[] SubscribedEvents, bool IsActive);
