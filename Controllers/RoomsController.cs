using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Salon isteklerini RoomService'e iletir. [Armanio] ekleme, düzenleme ve silme eklendi.
[ApiController]
[Route("api/rooms")]
public class RoomsController(RoomService service) : ControllerBase
{
    [HttpGet("getRooms")]
    [EndpointSummary("Salonları listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RoomDto>>> GetRooms()
    {
        return Ok(await service.GetRoomsAsync());
    }

    [HttpGet("getRoomById/{id:int}")]
    [EndpointSummary("Tek salonu getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomDto>> GetById(int id) => Ok(await service.GetByIdAsync(id));

    [HttpPost("createRoom")]
    [EndpointSummary("Yeni salon ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RoomDto>> Create(RoomRequest request)
    {
        var room = await service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = room.Id }, room);
    }

    [HttpPut("updateRoom/{id:int}")]
    [EndpointSummary("Salonun adını ve kontenjanını değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomDto>> Update(int id, RoomRequest request) => Ok(await service.UpdateAsync(id, request));

    // Salonda oturum varsa servis 409 Conflict döndürür ve oturumları taşımayı söyler.
    [HttpDelete("deleteRoom/{id:int}")]
    [EndpointSummary("Salonu siler; salonda oturum varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}
