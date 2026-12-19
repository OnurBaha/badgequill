using BadgeQuill.Application.Features.Analytics;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/analytics")]
[Authorize]
public sealed class AnalyticsController(ISender sender) : ControllerBase
{
    [HttpGet("overview")]
    [ProducesResponseType<AnalyticsOverviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AnalyticsOverviewDto>> GetOverviewAsync(
        [FromQuery] int trendDays = 30,
        CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetAnalyticsOverviewQuery(trendDays), cancellationToken);
        return Ok(result);
    }
}
