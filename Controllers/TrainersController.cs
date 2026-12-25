using Microsoft.AspNetCore.Mvc;
using StudioManagement.DTOs;
using StudioManagement.Services;

namespace StudioManagement.Controllers;

// Eğitmen listesi ve saatlik ücret isteklerini karşılar. [Armanio] ekleme, düzenleme ve silme eklendi.
[ApiController]
[Route("api/trainers")]
public class TrainersController(TrainerService service) : ControllerBase
{
    [HttpGet("getTrainers")]
    [EndpointSummary("Eğitmenleri listeler")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TrainerDto>>> GetTrainers()
    {
        return Ok(await service.GetTrainersAsync());
    }

    [HttpGet("getTrainerById/{id:int}")]
    [EndpointSummary("Tek eğitmeni getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainerDto>> GetById(int id) => Ok(await service.GetByIdAsync(id));

    [HttpPost("createTrainer")]
    [EndpointSummary("Yeni eğitmen ekler")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TrainerDto>> Create(TrainerRequest request)
    {
        var trainer = await service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id = trainer.Id }, trainer);
    }

    [HttpPut("updateTrainer/{id:int}")]
    [EndpointSummary("Eğitmenin bilgilerini değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainerDto>> Update(int id, TrainerRequest request) => Ok(await service.UpdateAsync(id, request));

    [HttpDelete("deleteTrainer/{id:int}")]
    [EndpointSummary("Eğitmeni siler; oturumu varsa 409 döner")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }

    [HttpGet("getTrainerFee/{id:int}")]
    [EndpointSummary("Eğitmenin saatlik ücretini getirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainerFeeDto>> GetFee(int id)
    {
        return Ok(await service.GetTrainerFeeAsync(id));
    }

    [HttpPut("updateTrainerFee/{id:int}")]
    [EndpointSummary("Eğitmenin saatlik ücretini değiştirir")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainerFeeDto>> UpdateFee(int id, TrainerFeeRequest request)
    {
        return Ok(await service.UpdateTrainerFeeAsync(id, request));
    }
}
