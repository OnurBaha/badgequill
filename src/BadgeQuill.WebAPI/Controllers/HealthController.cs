using BadgeQuill.Core.Options;
using BadgeQuill.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BadgeQuill.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly BrandOptions _brandOptions;

    public HealthController(ApplicationDbContext dbContext, IOptions<BrandOptions> brandOptions)
    {
        _dbContext = dbContext;
        _brandOptions = brandOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken)
    {
        var canConnect = await _dbContext.Database.CanConnectAsync(cancellationToken);

        return Ok(new
        {
            status = canConnect ? "Healthy" : "Degraded",
            database = canConnect ? "Connected" : "Unreachable",
            brand = _brandOptions.BrandName,
            studio = _brandOptions.StudioName,
            utcTime = DateTime.UtcNow
        });
    }
}
