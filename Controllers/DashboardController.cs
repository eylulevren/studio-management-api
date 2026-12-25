using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Ana sayfanın özet isteğini DashboardService’e iletir.
[ApiController]
[Route("api/dashboard")]
public class DashboardController(DashboardService service) : ControllerBase
{
    [HttpGet("getDashboardSummary")]
    [EndpointSummary("Salon, üye ve eğitmen sayılarını getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary()
    {
        return Ok(await service.GetSummaryAsync());
    }
}
