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
    public async Task<ActionResult<IReadOnlyList<MemberDto>>> GetMembers()
    {
        // Listeyi MemberService'ten alıp 200 OK ile arayüze döndürür.
        return Ok(await members.GetMembersAsync());
    }

    [HttpGet("getMemberById/{id:int}")]
    [EndpointSummary("Tek üyeyi getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberDto>> GetById(int id)
    {
        return Ok(await members.GetByIdAsync(id));
    }

    [HttpPost("createMember")]
    [EndpointSummary("Yeni üye ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MemberDto>> Create(MemberRequest request)
    {
        var member = await members.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = member.Id }, member);
    }

    [HttpPut("updateMember/{id:int}")]
    [EndpointSummary("Üyenin bilgilerini değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberDto>> Update(int id, MemberRequest request)
    {
        return Ok(await members.UpdateAsync(id, request));
    }

    // [Armanio] Seçilen kimlikteki üyeyi siler. Aynı adlı başka üye etkilenmez.
    [HttpDelete("deleteMember/{id:int}")]
    [EndpointSummary("Üyeyi ve bağlı kayıtlarını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        await members.DeleteAsync(id);
        return NoContent();
    }

    [HttpGet("getMemberLessons/{id:int}")]
    [EndpointSummary("Üyenin ders türlerini getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberLessonsDto>> GetLessons(int id)
    {
        return Ok(await lessons.GetLessonsAsync(id));
    }

    [HttpPut("updateMemberLessons/{id:int}")]
    [EndpointSummary("Üyenin ders türlerini gönderilen listeyle değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MemberLessonsDto>> UpdateLessons(int id, MemberLessonsRequest request)
    {
        return Ok(await lessons.UpdateLessonsAsync(id, request));
    }

    [HttpGet("getMemberMonthlyFee/{id:int}")]
    [EndpointSummary("Üyenin aylık aidat tutarını getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MonthlyFeeDto>> GetMonthlyFee(int id)
    {
        return Ok(await fees.GetMonthlyFeeAsync(id));
    }

    [HttpPut("updateMemberMonthlyFee/{id:int}")]
    [EndpointSummary("Üyenin aylık aidat tutarını değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MonthlyFeeDto>> UpdateMonthlyFee(int id, MonthlyFeeRequest request)
    {
        return Ok(await fees.UpdateMonthlyFeeAsync(id, request));
    }

    [HttpGet("getMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin bir döneme ait aidatını getirir (dönem: yyyy-MM)")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MembershipDueDto>> GetDue(int id, string period)
    {
        return Ok(await fees.GetDueAsync(id, period));
    }

    [HttpPut("updateMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin dönem aidatını kaydeder veya değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MembershipDueDto>> UpdateDue(int id, string period, MembershipDueRequest request)
    {
        return Ok(await fees.UpdateDueAsync(id, period, request));
    }

    // [Armanio] Hatalı aidat kaydını siler.
    [HttpDelete("deleteMemberDue/{id:int}/{period}")]
    [EndpointSummary("Üyenin dönem aidatı kaydını siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteDue(int id, string period)
    {
        await fees.DeleteDueAsync(id, period);
        return NoContent();
    }

    // [Armanio] Üye–oturum katılım kayıtları.
    [HttpGet("getMemberSessions/{id:int}")]
    [EndpointSummary("Üyenin katıldığı oturumları listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<MemberSessionDto>>> GetSessions(int id) => Ok(await lessons.GetSessionsAsync(id));

    [HttpPost("createMemberSession/{id:int}")]
    [EndpointSummary("Üyeyi oturuma ekler; zaten kayıtlıysa veya saat çakışırsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<MemberSessionDto>>> AddSession(int id, MemberSessionRequest request)
    {
        var result = await lessons.AddSessionAsync(id, request);
        return CreatedAtAction(nameof(GetSessions), new { id }, result);
    }

    // Yalnızca bu üye–oturum kaydı silinir; üye ve oturum korunur.
    [HttpDelete("deleteMemberSession/{id:int}/{sessionId:int}")]
    [EndpointSummary("Üyeyi oturumdan çıkarır")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveSession(int id, int sessionId)
    {
        await lessons.RemoveSessionAsync(id, sessionId);
        return NoContent();
    }
}
