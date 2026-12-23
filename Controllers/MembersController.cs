using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Üye, ders kaydı ve aidat isteklerini ilgili servislere yönlendirir.
[ApiController]
[Route("api/members")]
public class MembersController(
    MemberService members,
    MemberLessonService lessons,
    MembershipFeeService fees) : ControllerBase
{
    [HttpGet("getMembers")]
    [EndpointSummary("Üyeleri listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<MemberDto>> GetMembers()
    {
        // Listeyi MemberService'ten alıp 200 OK ile arayüze döndürür.
        return Ok(members.GetMembers());
    }

    [HttpGet("getMemberById/{id:int}")]
    [EndpointSummary("Tek üyeyi getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MemberDto> GetById(int id)
    {
        return Ok(members.GetById(id));
    }

    [HttpPost("createMember")]
    [EndpointSummary("Yeni üye ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<MemberDto> Create(MemberRequest request)
    {
        var member = members.Create(request);
        return CreatedAtAction(nameof(GetById), new { id = member.Id }, member);
    }

    [HttpPut("updateMember/{id:int}")]
    [EndpointSummary("Üyenin bilgilerini değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MemberDto> Update(int id, MemberRequest request)
    {
        return Ok(members.Update(id, request));
    }

    // [Armanio] Seçilen kimlikteki üyeyi siler. Aynı adlı başka üye etkilenmez.
    [HttpDelete("deleteMember/{id:int}")]
    [EndpointSummary("Üyeyi ve bağlı kayıtlarını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Delete(int id)
    {
        members.Delete(id);
        return NoContent();
    }

    [HttpGet("getMemberLessons/{id:int}")]
    [EndpointSummary("Üyenin ders türlerini getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MemberLessonsDto> GetLessons(int id)
    {
        return Ok(lessons.GetLessons(id));
    }

    [HttpPut("updateMemberLessons/{id:int}")]
    [EndpointSummary("Üyenin ders türlerini gönderilen listeyle değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<MemberLessonsDto> UpdateLessons(int id, MemberLessonsRequest request)
    {
        return Ok(lessons.UpdateLessons(id, request));
    }

    [HttpGet("getMemberMonthlyFee/{id:int}")]
    [EndpointSummary("Üyenin aylık aidat tutarını getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MonthlyFeeDto> GetMonthlyFee(int id)
    {
        return Ok(fees.GetMonthlyFee(id));
    }

    [HttpPut("updateMemberMonthlyFee/{id:int}")]
    [EndpointSummary("Üyenin aylık aidat tutarını değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MonthlyFeeDto> UpdateMonthlyFee(int id, MonthlyFeeRequest request)
    {
        return Ok(fees.UpdateMonthlyFee(id, request));
    }

    [HttpGet("getMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin bir döneme ait aidatını getirir (dönem: yyyy-MM)")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MembershipDueDto> GetDue(int id, string period)
    {
        return Ok(fees.GetDue(id, period));
    }

    [HttpPut("updateMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin dönem aidatını kaydeder veya değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<MembershipDueDto> UpdateDue(int id, string period, MembershipDueRequest request)
    {
        return Ok(fees.UpdateDue(id, period, request));
    }

    // [Armanio] Hatalı aidat kaydını siler.
    [HttpDelete("deleteMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin dönem aidatı kaydını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult DeleteDue(int id, string period)
    {
        fees.DeleteDue(id, period);
        return NoContent();
    }

    // [Armanio] Üye–oturum katılım kayıtları.
    [HttpGet("getMemberSessions/{id:int}")]
    [EndpointSummary("Üyenin katıldığı oturumları listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<MemberSessionDto>> GetSessions(int id) => Ok(lessons.GetSessions(id));

    [HttpPost("createMemberSession/{id:int}")]
    [EndpointSummary("Üyeyi oturuma ekler; zaten kayıtlıysa veya saat çakışırsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<IReadOnlyList<MemberSessionDto>> AddSession(int id, MemberSessionRequest request)
    {
        var result = lessons.AddSession(id, request);
        return CreatedAtAction(nameof(GetSessions), new { id }, result);
    }

    // Yalnızca bu üye–oturum kaydı silinir; üye ve oturum korunur.
    [HttpDelete("deleteMemberSession/{id:int}/{sessionId:int}")]
    [EndpointSummary("Üyeyi oturumdan çıkarır")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult RemoveSession(int id, int sessionId)
    {
        lessons.RemoveSession(id, sessionId);
        return NoContent();
    }
}
