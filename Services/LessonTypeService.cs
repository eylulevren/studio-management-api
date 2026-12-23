using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Ders türlerini listeler; [Armanio] ekleme, ad değiştirme ve korumalı silme kurallarını uygular.
public class LessonTypeService(IStudioRepository repository)
{
    public IReadOnlyList<LookupDto> GetLessonTypes()
    {
        return repository.GetLessonTypes()
            .Select(x => new LookupDto(x.Id, x.Name))
            .ToArray();
    }

    public LookupDto GetById(int id) => ToDto(GetRequired(id));

    public LookupDto Create(NameRequest request) => ToDto(repository.AddLessonType(ValidateUniqueName(request.Name, null)));

    public LookupDto Update(int id, NameRequest request)
    {
        var updated = GetRequired(id) with { Name = ValidateUniqueName(request.Name, id) };
        repository.UpdateLessonType(updated);
        return ToDto(updated);
    }

    // Programda kullanılan veya üyelerin kayıtlı olduğu ders türü silinmez (409).
    public void Delete(int id)
    {
        GetRequired(id);
        var sessionCount = repository.CountSessions(lessonTypeId: id);
        if (sessionCount > 0)
            throw new ConflictException($"Bu ders türü {sessionCount} oturumda kullanılıyor. Önce bu oturumları başka bir ders türüne geçirin veya silin.");
        var enrollmentCount = repository.CountEnrollmentsForLessonType(id);
        if (enrollmentCount > 0)
            throw new ConflictException($"{enrollmentCount} üye bu ders türüne kayıtlı. Önce Ders Kayıtları ekranından bu kayıtları kaldırın.");
        repository.DeleteLessonType(id);
    }

    private LessonType GetRequired(int id) =>
        repository.GetLessonTypes().FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Ders türü bulunamadı.");

    private string ValidateUniqueName(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Ders türü adı");
        if (repository.GetLessonTypes().Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir ders türü zaten var; farklı bir ad girin.");
        return name;
    }

    private static LookupDto ToDto(LessonType lesson) => new(lesson.Id, lesson.Name);
}
