using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Salonları listeler; [Armanio] ekleme, ad değiştirme ve korumalı silme kurallarını uygular.
public class RoomService(IStudioRepository repository, StudioClock clock, WaitlistService waitlist)
{
    public async Task<IReadOnlyList<RoomDto>> GetRoomsAsync() => (await repository.GetRoomsAsync()).Select(ToDto).ToArray();

    public async Task<RoomDto> GetByIdAsync(int id) => ToDto(await GetRequiredRoomAsync(id));

    public async Task<RoomDto> CreateAsync(RoomRequest request)
    {
        var name = await ValidateUniqueNameAsync(request.Name, null);
        return ToDto(await repository.AddRoomAsync(name, Limit(request.Capacity)));
    }

    public async Task<RoomDto> UpdateAsync(int id, RoomRequest request)
    {
        var room = await GetRequiredRoomAsync(id);
        var updated = room with
        {
            Name = await ValidateUniqueNameAsync(request.Name, id),
            Capacity = request.Capacity is null ? room.Capacity : Limit(request.Capacity)
        };
        if (updated.Capacity < room.Capacity || (room.Capacity is null && updated.Capacity is not null))
            await EnsureUpcomingFitAsync(id, updated.Capacity!.Value);
        await repository.UpdateRoomAsync(updated);
        // Kontenjan artınca bekleme listesindeki üyeler derslere alınır.
        if (room.Capacity is not null && (updated.Capacity is null || updated.Capacity > room.Capacity))
            foreach (var session in await repository.GetSessionsAsync(roomId: id))
                await waitlist.PromoteAsync(session.Id);
        return ToDto(updated);
    }

    private static int? Limit(int? capacity) => capacity is > 0 ? capacity : null;

    // [Armanio] Kontenjan, yaklaşan bir derse zaten kayıtlı üye sayısının altına indirilemez.
    private async Task EnsureUpcomingFitAsync(int roomId, int capacity)
    {
        var fullest = 0;
        foreach (var session in (await repository.GetSessionsAsync(roomId: roomId)).Where(x => !x.HasStarted(clock.Now)))
            fullest = Math.Max(fullest, (await repository.GetBookingsForSessionAsync(session.Id)).Count);
        if (fullest > capacity)
            throw new ConflictException($"Bu salondaki bir derse {fullest} üye kayıtlı; kontenjan {fullest} sayısından az olamaz.");
    }

    // Salona bağlı oturum varsa silme engellenir (409). Önce oturumları başka salona taşımak gerekir.
    public async Task DeleteAsync(int id)
    {
        await GetRequiredRoomAsync(id);
        // Geçmiş dersler "planlı" sayılmaz ama salona bağlı oldukları için onlar da silmeyi engeller.
        var sessions = await repository.GetSessionsAsync(roomId: id);
        if (sessions.Count > 0)
        {
            var upcoming = sessions.Count(x => !x.HasStarted(clock.Now));
            throw new ConflictException($"Bu salona bağlı {sessions.Count} oturum var ({upcoming} planlı, {sessions.Count - upcoming} geçmiş). Salonu silmeden önce Ders Programı'nda bu oturumları başka bir salona taşıyın veya silin.");
        }
        await repository.DeleteRoomAsync(id);
    }

    private async Task<Room> GetRequiredRoomAsync(int id) =>
        (await repository.GetRoomsAsync()).FirstOrDefault(x => x.Id == id) ?? throw new KeyNotFoundException("Salon bulunamadı.");

    private async Task<string> ValidateUniqueNameAsync(string? value, int? currentId)
    {
        var name = InputRules.Name(value, "Salon adı");
        if ((await repository.GetRoomsAsync()).Any(x => x.Id != currentId && InputRules.SameName(x.Name, name)))
            throw new ValidationException("Bu adda bir salon zaten var; farklı bir ad girin.");
        return name;
    }

    private static RoomDto ToDto(Room room) => new(room.Id, room.Name, room.Capacity);
}
