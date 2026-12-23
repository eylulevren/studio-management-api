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
    public ActionResult<IReadOnlyList<RoomDto>> GetRooms()
    {
        return Ok(service.GetRooms());
    }

    [HttpGet("getRoomById/{id:int}")]
    [EndpointSummary("Tek salonu getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<RoomDto> GetById(int id) => Ok(service.GetById(id));

    [HttpPost("createRoom")]
    [EndpointSummary("Yeni salon ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<RoomDto> Create(RoomRequest request)
    {
        var room = service.Create(request);
        return CreatedAtAction(nameof(GetById), new { id = room.Id }, room);
    }

    [HttpPut("updateRoom/{id:int}")]
    [EndpointSummary("Salonun adını ve kontenjanını değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<RoomDto> Update(int id, RoomRequest request) => Ok(service.Update(id, request));

    // Salonda oturum varsa servis 409 Conflict döndürür ve oturumları taşımayı söyler.
    [HttpDelete("deleteRoom/{id:int}")]
    [EndpointSummary("Salonu siler; salonda oturum varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult Delete(int id)
    {
        service.Delete(id);
        return NoContent();
    }
}
