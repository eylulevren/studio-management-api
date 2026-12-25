using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Ders türlerini listeler; [Armanio] ekleme, ad değiştirme ve korumalı silme kurallarını uygular.
public class LessonTypeService(IStudioRepository repository)
{
    public async Task<IReadOnlyList<LookupDto>> GetLessonTypesAsync()
    {
        return (await repository.GetLessonTypesAsync())
            .Select(x => new LookupDto(x.Id, x.Name))
            .ToArray();
    }

    public async Task<LookupDto> GetByIdAsync(int id) => ToDto(await GetRequiredAsync(id));

    public async Task<LookupDto> CreateAsync(NameRequest request) =>
        ToDto(await repository.AddLessonTypeAsync(await ValidateUniqueNameAsync(request.Name, null)));

    public async Task<LookupDto> UpdateAsync(int id, NameRequest request)
    {
        var updated = await GetRequiredAsync(id) with { Name = await ValidateUniqueNameAsync(request.Name, id) };
        await repository.UpdateLessonTypeAsync(updated);
        return ToDto(updated);
    }

    // Programda kullanılan veya üyelerin kayıtlı olduğu ders türü silinmez (409).
    public async Task DeleteAsync(int id)
    {
        await GetRequiredAsync(id);
        var sessionCount = await repository.CountSessionsAsync(lessonTypeId: id);
        if (sessionCount > 0)
            throw new ConflictException($"Bu ders türü {sessionCount} oturumda kullanılıyor. Önce bu oturumları başka bir ders türüne geçirin veya silin.");
        var enrollmentCount = await repository.CountEnrollmentsForLessonTypeAsync(id);
        if (enrollmentCount > 0)
            throw new ConflictException($"{enrollmentCount} üye bu ders türüne kayıtlı. Önce Ders Kayıtları ekranından bu kayıtları kaldırın.");
        await repository.DeleteLessonTypeAsync(id);
    }

    private async Task<LessonType> GetRequiredAsync(int id) =>
        (await repository.GetLessonTypesAsync()).FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Ders türü bulunamadı.");

    private async Task<string> ValidateUniqueNameAsync(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Ders türü adı");
        if ((await repository.GetLessonTypesAsync()).Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir ders türü zaten var; farklı bir ad girin.");
        return name;
    }

    private static LookupDto ToDto(LessonType lesson) => new(lesson.Id, lesson.Name);
}
