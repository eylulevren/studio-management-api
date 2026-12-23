using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Programı listeler; oturum ekleme, güncelleme ve [Armanio] silme isteklerini servise iletir.
[ApiController]
[Route("api/sessions")]
public class SessionsController(SessionService service) : ControllerBase
{
    [HttpGet("getTodaySessions")]
    [EndpointSummary("Bugünün oturumlarını listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<TodaySessionDto>> GetToday()
    {
        return Ok(service.GetToday());
    }

    [HttpGet("getSessions")]
    [EndpointSummary("Oturumları listeler; tarih ve salon filtresi isteğe bağlıdır")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<SessionDto>> GetSessions([FromQuery] DateOnly? date, [FromQuery] int? roomId)
        => Ok(service.GetSessions(date, roomId));

    // [Armanio] Haftalık takvim: date verilmezse bu hafta (Pazartesi–Pazar).
    [HttpGet("getWeeklySessions")]
    [EndpointSummary("Haftalık programı getirir; tarih verilmezse bu hafta")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<WeeklySessionsDto> GetWeek([FromQuery] DateOnly? date) => Ok(service.GetWeek(date));

    [HttpGet("getSessionById/{id:int}")]
    [EndpointSummary("Tek oturumu getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<SessionDto> GetById(int id)
    {
        return Ok(service.GetById(id));
    }

    [HttpPost("createSession")]
    [EndpointSummary("Yeni oturum ekler; salon veya eğitmen doluysa 409 döner")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<SessionDto> Create(SessionRequest request)
    {
        var session = service.Create(request);
        // 201 yanıtının Location başlığı, yeni oturumun okunabileceği adresi gösterir.
        return CreatedAtAction(nameof(GetById), new { id = session.Id }, session);
    }

    // [Armanio] Örnek gövde: {"from":"2026-12-14","to":"2026-12-21","includeMembers":true}
    [HttpPost("copyWeek")]
    [EndpointSummary("Bir haftanın programını başka haftaya kopyalar; çakışanları atlar")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<CopyWeekDto> CopyWeek(CopyWeekRequest request) => Ok(service.CopyWeek(request));

    [HttpPut("updateSession/{id:int}")]
    [EndpointSummary("Oturumu değiştirir; çakışma varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<SessionDto> Update(int id, SessionRequest request)
    {
        return Ok(service.Update(id, request));
    }

    // [Armanio] Oturumu ve ona bağlı katılım kayıtlarını siler; üyeler silinmez.
    [HttpDelete("deleteSession/{id:int}")]
    [EndpointSummary("Oturumu ve katılım kayıtlarını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Delete(int id)
    {
        service.Delete(id);
        return NoContent();
    }
}
