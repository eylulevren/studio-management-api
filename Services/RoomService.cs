using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Salonları listeler; [Armanio] ekleme, ad değiştirme ve korumalı silme kurallarını uygular.
public class RoomService(IStudioRepository repository, StudioClock clock)
{
    public IReadOnlyList<RoomDto> GetRooms() => repository.GetRooms().Select(ToDto).ToArray();

    public RoomDto GetById(int id) => ToDto(GetRequiredRoom(id));

    public RoomDto Create(RoomRequest request)
    {
        var name = ValidateUniqueName(request.Name, null);
        return ToDto(repository.AddRoom(name, Limit(request.Capacity)));
    }

    public RoomDto Update(int id, RoomRequest request)
    {
        var room = GetRequiredRoom(id);
        var updated = room with
        {
            Name = ValidateUniqueName(request.Name, id),
            Capacity = request.Capacity is null ? room.Capacity : Limit(request.Capacity)
        };
        if (updated.Capacity < room.Capacity || (room.Capacity is null && updated.Capacity is not null))
            EnsureUpcomingFit(id, updated.Capacity!.Value);
        repository.UpdateRoom(updated);
        return ToDto(updated);
    }

    private static int? Limit(int? capacity) => capacity is > 0 ? capacity : null;

    // [Armanio] Kontenjan, yaklaşan bir derse zaten kayıtlı üye sayısının altına indirilemez.
    private void EnsureUpcomingFit(int roomId, int capacity)
    {
        var fullest = repository.GetSessions(roomId: roomId).Where(x => !x.HasStarted(clock.Now))
            .Select(x => repository.GetBookingsForSession(x.Id).Count).DefaultIfEmpty(0).Max();
        if (fullest > capacity)
            throw new ConflictException($"Bu salondaki bir derse {fullest} üye kayıtlı; kontenjan {fullest} sayısından az olamaz.");
    }

    // Salona bağlı oturum varsa silme engellenir (409). Önce oturumları başka salona taşımak gerekir.
    public void Delete(int id)
    {
        GetRequiredRoom(id);
        // Geçmiş dersler "planlı" sayılmaz ama salona bağlı oldukları için onlar da silmeyi engeller.
        var sessions = repository.GetSessions(roomId: id);
        if (sessions.Count > 0)
        {
            var upcoming = sessions.Count(x => !x.HasStarted(clock.Now));
            throw new ConflictException($"Bu salona bağlı {sessions.Count} oturum var ({upcoming} planlı, {sessions.Count - upcoming} geçmiş). Salonu silmeden önce Ders Programı'nda bu oturumları başka bir salona taşıyın veya silin.");
        }
        repository.DeleteRoom(id);
    }

    private Room GetRequiredRoom(int id) =>
        repository.GetRooms().FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Salon bulunamadı.");

    private string ValidateUniqueName(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Salon adı");
        if (repository.GetRooms().Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir salon zaten var; farklı bir ad girin.");
        return name;
    }

    private static RoomDto ToDto(Room room) => new(room.Id, room.Name, room.Capacity);
}
