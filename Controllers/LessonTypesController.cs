using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Ders türü isteklerini LessonTypeService'e iletir. [Armanio] ekleme, düzenleme ve silme eklendi.
[ApiController]
[Route("api/lesson-types")]
public class LessonTypesController(LessonTypeService service) : ControllerBase
{
    [HttpGet("getLessonTypes")]
    [EndpointSummary("Ders türlerini listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LookupDto>>> GetLessonTypes()
    {
        return Ok(await service.GetLessonTypesAsync());
    }

    [HttpGet("getLessonTypeById/{id:int}")]
    [EndpointSummary("Tek ders türünü getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LookupDto>> GetById(int id) => Ok(await service.GetByIdAsync(id));

    [HttpPost("createLessonType")]
    [EndpointSummary("Yeni ders türü ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LookupDto>> Create(NameRequest request)
    {
        var lesson = await service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = lesson.Id }, lesson);
    }

    [HttpPut("updateLessonType/{id:int}")]
    [EndpointSummary("Ders türünün adını değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LookupDto>> Update(int id, NameRequest request) => Ok(await service.UpdateAsync(id, request));

    [HttpDelete("deleteLessonType/{id:int}")]
    [EndpointSummary("Ders türünü siler; oturumu veya kayıtlı üyesi varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}
