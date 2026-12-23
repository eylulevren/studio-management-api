using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// [Armanio] Gecikmiş aidat uyarısı, eğitmen hakedişi, salon doluluğu ve yoklama.
// Örnek: /api/insights/getTrainerPayouts?period=2026-12
[ApiController]
[Route("api/insights")]
public class InsightsController(InsightService service) : ControllerBase
{
    [HttpGet("getOverdueDues")]
    [EndpointSummary("Gecikmiş aidatları listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<OverdueDuesDto> GetOverdueDues() => Ok(service.GetOverdueDues());

    [HttpGet("getTrainerPayouts")]
    [EndpointSummary("Eğitmen hakedişlerini getirir; dönem verilmezse bu ay")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<TrainerPayoutReportDto> GetTrainerPayouts([FromQuery] string? period)
        => Ok(service.GetTrainerPayouts(period));

    [HttpGet("getOccupancy")]
    [EndpointSummary("Salon doluluğunu ve ders ilgisini getirir; dönem verilmezse bu ay")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<OccupancyReportDto> GetOccupancy([FromQuery] string? period)
        => Ok(service.GetOccupancy(period));

    [HttpGet("getAttendance/{sessionId:int}")]
    [EndpointSummary("Oturumun yoklama listesini getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<AttendanceDto> GetAttendance(int sessionId) => Ok(service.GetAttendance(sessionId));

    // Gövde: {"attended": true} geldi, {"attended": false} gelmedi, {"attended": null} temizle.
    [HttpPut("updateAttendance/{sessionId:int}/{memberId:int}")]
    [EndpointSummary("Üyenin yoklamasını işaretler veya temizler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<AttendanceDto> UpdateAttendance(int sessionId, int memberId, AttendanceRequest request)
        => Ok(service.SetAttendance(sessionId, memberId, request));
}
