using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// [Armanio] Dolu dersler için bekleme listesi.
[ApiController]
[Route("api/waitlist")]
public class WaitlistController(WaitlistService service) : ControllerBase
{
    [HttpGet("getWaitlist/{sessionId:int}")]
    [EndpointSummary("Oturumun bekleme listesini getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WaitlistDto>> GetWaitlist(int sessionId) => Ok(await service.GetAsync(sessionId));

    // Gövde: {"memberId": 3}
    [HttpPost("createEntry/{sessionId:int}")]
    [EndpointSummary("Üyeyi dolu dersin bekleme listesine yazar")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<WaitlistDto>> Create(int sessionId, WaitlistRequest request)
    {
        var result = await service.AddAsync(sessionId, request.MemberId);
        return CreatedAtAction(nameof(GetWaitlist), new { sessionId }, result);
    }

    [HttpDelete("deleteEntry/{sessionId:int}/{memberId:int}")]
    [EndpointSummary("Üyeyi bekleme listesinden çıkarır")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int sessionId, int memberId)
    {
        await service.RemoveAsync(sessionId, memberId);
        return NoContent();
    }
}
