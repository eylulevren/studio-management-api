using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Eğitmen listesini ve saatlik ücret bilgisini yönetir; [Armanio] ekleme, düzenleme ve korumalı silme eklendi.
public class TrainerService(IStudioRepository repository, StudioClock clock)
{
    public IReadOnlyList<TrainerDto> GetTrainers()
    {
        return repository.GetTrainers()
            .Select(x => new TrainerDto(x.Id, x.Name, x.HourlyFee, "TRY"))
            .ToArray();
    }

    public TrainerDto GetById(int id)
    {
        var trainer = repository.GetTrainer(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        return new TrainerDto(trainer.Id, trainer.Name, trainer.HourlyFee, "TRY");
    }

    public TrainerFeeDto GetTrainerFee(int id)
    {
        var trainer = repository.GetTrainer(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        return new TrainerFeeDto(trainer.Id, trainer.HourlyFee, "TRY");
    }

    public TrainerFeeDto UpdateTrainerFee(int id, TrainerFeeRequest request)
    {
        var trainer = repository.GetTrainer(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        var amount = InputRules.Money(request.HourlyFee, "Saatlik ücret");
        // [Armanio] Yeni ücret bugünden itibaren geçerlidir; önceki derslerin hakedişi değişmez.
        repository.UpdateTrainer(trainer with { HourlyFee = amount }, clock.Today);
        return GetTrainerFee(id);
    }

    public TrainerDto Create(TrainerRequest request)
    {
        var name = ValidateUniqueName(request.Name, null);
        var fee = InputRules.Money(request.HourlyFee, "Saatlik ücret");
        var trainer = repository.AddTrainer(name, fee, clock.Today);
        return GetById(trainer.Id);
    }

    public TrainerDto Update(int id, TrainerRequest request)
    {
        var trainer = repository.GetTrainer(id) ?? throw new KeyNotFoundException("Eğitmen bulunamadı.");
        repository.UpdateTrainer(trainer with
        {
            Name = ValidateUniqueName(request.Name, id),
            HourlyFee = InputRules.Money(request.HourlyFee, "Saatlik ücret")
        }, clock.Today);
        return GetById(id);
    }

    // Programda dersi olan eğitmen silinmez (409); önce oturumlar başka eğitmene verilmeli.
    public void Delete(int id)
    {
        if (repository.GetTrainer(id) is null) throw new KeyNotFoundException("Eğitmen bulunamadı.");
        var sessionCount = repository.CountSessions(trainerId: id);
        if (sessionCount > 0)
            throw new ConflictException($"Bu eğitmenin {sessionCount} oturumu var. Silmeden önce Ders Programı'nda bu oturumları başka bir eğitmene verin veya silin.");
        repository.DeleteTrainer(id);
    }

    private string ValidateUniqueName(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Eğitmen adı");
        if (repository.GetTrainers().Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir eğitmen zaten var; farklı bir ad girin.");
        return name;
    }
}
