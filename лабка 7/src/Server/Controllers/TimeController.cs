namespace Server.Controllers;

using Server.Contracts;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class TimeController : ControllerBase
{
    private readonly int _timeSynchronizationDelayMs;

    public TimeController(IConfiguration configuration)
    {
        _timeSynchronizationDelayMs =
            configuration.GetValue<int>(
                "Lab4:TimeSynchronizationDelayMs"
            );
    }

    [HttpGet]
    public async Task<ActionResult<TimeResponse>> GetTime()
    {
        await Task.Delay(_timeSynchronizationDelayMs);
        return Ok(
            new TimeResponse
            {
                ServerTime = DateTime.UtcNow
            }
        );
    }
}
