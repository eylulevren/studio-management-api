using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Eğitmen listesini ve saatlik ücret bilgisini yönetir; [Armanio] ekleme, düzenleme ve korumalı silme eklendi.
public class TrainerService(IStudioRepository repository, StudioClock clock)
{
    public async Task<IReadOnlyList<TrainerDto>> GetTrainersAsync()
    {
        return (await repository.GetTrainersAsync())
            .Select(x => new TrainerDto(x.Id, x.Name, x.HourlyFee, "TRY"))
            .ToArray();
    }

    public async Task<TrainerDto> GetByIdAsync(int id)
    {
        var trainer = await repository.GetTrainerAsync(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        return new TrainerDto(trainer.Id, trainer.Name, trainer.HourlyFee, "TRY");
    }

    public async Task<TrainerFeeDto> GetTrainerFeeAsync(int id)
    {
        var trainer = await repository.GetTrainerAsync(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        return new TrainerFeeDto(trainer.Id, trainer.HourlyFee, "TRY");
    }

    public async Task<TrainerFeeDto> UpdateTrainerFeeAsync(int id, TrainerFeeRequest request)
    {
        var trainer = await repository.GetTrainerAsync(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        var amount = InputRules.Money(request.HourlyFee, "Saatlik ücret");
        // [Armanio] Yeni ücret bugünden itibaren geçerlidir; önceki derslerin hakedişi değişmez.
        await repository.UpdateTrainerAsync(trainer with { HourlyFee = amount }, clock.Today);
        return await GetTrainerFeeAsync(id);
    }

    public async Task<TrainerDto> CreateAsync(TrainerRequest request)
    {
        var name = await ValidateUniqueNameAsync(request.Name, null);
        var fee = InputRules.Money(request.HourlyFee, "Saatlik ücret");
        var trainer = await repository.AddTrainerAsync(name, fee, clock.Today);
        return await GetByIdAsync(trainer.Id);
    }

    public async Task<TrainerDto> UpdateAsync(int id, TrainerRequest request)
    {
        var trainer = await repository.GetTrainerAsync(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        await repository.UpdateTrainerAsync(trainer with
        {
            Name = await ValidateUniqueNameAsync(request.Name, id),
            HourlyFee = InputRules.Money(request.HourlyFee, "Saatlik ücret")
        }, clock.Today);
        return await GetByIdAsync(id);
    }

    // Programda dersi olan eğitmen silinmez (409); önce oturumlar başka eğitmene verilmeli.
    public async Task DeleteAsync(int id)
    {
        if (await repository.GetTrainerAsync(id) is null) throw new KeyNotFoundException("Eğitmen bulunamadı.");
        var sessionCount = await repository.CountSessionsAsync(trainerId: id);
        if (sessionCount > 0)
            throw new ConflictException($"Bu eğitmenin {sessionCount} oturumu var. Silmeden önce Ders Programı'nda bu oturumları başka bir eğitmene verin veya silin.");
        await repository.DeleteTrainerAsync(id);
    }

    private async Task<string> ValidateUniqueNameAsync(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Eğitmen adı");
        if ((await repository.GetTrainersAsync()).Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir eğitmen zaten var; farklı bir ad girin.");
        return name;
    }
}
