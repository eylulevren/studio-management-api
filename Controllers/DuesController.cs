using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// [Armanio] Aidatlar ekranı: tüm üyelerin aidatlarını listeler, ekler, durumunu değiştirir ve siler.
[ApiController]
[Route("api/dues")]
public class DuesController(MembershipFeeService fees) : ControllerBase
{
    // Örnek: /api/dues/getDues?period=2026-12&status=pending
    [HttpGet("getDues")]
    [EndpointSummary("Aidatları listeler; dönem, üye ve durum (all, paid, pending) filtresi isteğe bağlıdır")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<DueListItemDto>>> GetDues([FromQuery] string? period, [FromQuery] int? memberId, [FromQuery] string? status)
        => Ok(await fees.GetDuesAsync(period, memberId, status));

    // Örnek: /api/dues/getMembersWithoutDue?period=2026-12
    [HttpGet("getMembersWithoutDue")]
    [EndpointSummary("Dönemde aidat kaydı olmayan üyeleri listeler (dönem: yyyy-MM)")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<MemberWithoutDueDto>>> GetMembersWithoutDue(
        [FromQuery, Required(ErrorMessage = "Dönem yyyy-MM biçiminde olmalıdır; örnek: 2026-12.")] string? period)
        => Ok(await fees.GetMembersWithoutDueAsync(period));

    [HttpPost("createDue")]
    [EndpointSummary("Yeni aidat kaydı açar; aynı dönemde kayıt varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MembershipDueDto>> Create(CreateDueRequest request)
    {
        var due = await fees.CreateDueAsync(request);
        return Created($"/api/members/getMemberDue/{due.MemberId}/{due.Period}", due);
    }

    // Örnek gövde: {"period":"2026-12"} — aidatı girilmemiş üyelere aylık tutarlarıyla bekleyen kayıt açar.
    [HttpPost("createMissingDues")]
    [EndpointSummary("Dönemde kaydı olmayan üyelere bekleyen aidat açar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CreateMissingDuesDto>> CreateMissing(CreateMissingDuesRequest request)
        => Ok(await fees.CreateMissingDuesAsync(request));

    // Ödendi / bekliyor durumunu ve tutarı değiştirir.
    [HttpPut("updateDue/{memberId:int}/{period}")]
    [EndpointSummary("Aidatın tutarını ve ödeme durumunu değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MembershipDueDto>> Update(int memberId, string period, MembershipDueRequest request)
        => Ok(await fees.UpdateDueAsync(memberId, period, request));

    [HttpDelete("deleteDue/{memberId:int}/{period}")]
    [EndpointSummary("Aidat kaydını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int memberId, string period)
    {
        await fees.DeleteDueAsync(memberId, period);
        return NoContent();
    }
}
