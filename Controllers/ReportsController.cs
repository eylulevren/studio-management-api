using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// [Armanio] Tahsilat raporu. Örnek: /api/reports/getCollectionReport?type=weekly&date=2026-12-21
[ApiController]
[Route("api/reports")]
public class ReportsController(ReportService service) : ControllerBase
{
    [HttpGet("getCollectionReport")]
    [EndpointSummary("Haftalık (weekly) veya aylık (monthly) tahsilat raporunu getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CollectionReportDto>> GetCollectionReport([FromQuery] string? type, [FromQuery] DateOnly? date)
        => Ok(await service.GetCollectionReportAsync(type, date));
}
