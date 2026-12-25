using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// [Armanio] Bekleme listesi kuralları. Derste yer açılınca sıradaki uygun üye kendiliğinden derse alınır.
public class WaitlistService(IStudioRepository repository, StudioClock clock)
{
    public async Task<WaitlistDto> GetAsync(int sessionId)
    {
        var session = await GetSessionAsync(sessionId);
        var capacity = await CapacityAsync(session);
        var booked = (await repository.GetBookingsForSessionAsync(sessionId)).Select(x => x.MemberId).ToHashSet();
        var full = capacity is not null && booked.Count >= capacity;
        var names = (await repository.GetMembersAsync()).ToDictionary(x => x.Id, x => x.Name);
        var waiting = (await repository.GetWaitlistAsync(sessionId)).Where(names.ContainsKey).ToList();
        var candidates = new List<LookupDto>();
        if (repository.HasWaitlist && full && !session.HasStarted(clock.Now))
            candidates.AddRange((await repository.GetEnrolledMemberIdsAsync(session.LessonTypeId))
                .Where(id => !booked.Contains(id) && !waiting.Contains(id) && names.ContainsKey(id))
                .Select(id => new LookupDto(id, names[id])).OrderBy(x => x.Name));
        var rows = waiting.Select((id, index) => new WaitlistRowDto(index + 1, id, names[id])).ToArray();
        return new WaitlistDto(sessionId, repository.HasWaitlist, full, capacity, booked.Count, rows, candidates);
    }

    public async Task<WaitlistDto> AddAsync(int sessionId, int memberId)
    {
        var session = await GetSessionAsync(sessionId);
        if (!repository.HasWaitlist)
            throw new ConflictException("Bekleme listesi için database/07_waitlist_overlap.sql dosyasını çalıştırın ve API'yi yeniden başlatın.");
        if (await repository.GetMemberAsync(memberId) is null) throw new ValidationException("Seçilen üye mevcut değil.");
        if (session.HasStarted(clock.Now)) throw new ValidationException("Başlamış derste bekleme listesi açılamaz.");
        if (!(await repository.GetEnrollmentsAsync(memberId)).Any(x => x.LessonTypeId == session.LessonTypeId))
            throw new ValidationException("Üye bu oturumun ders türüne kayıtlı değil.");
        var bookings = await repository.GetBookingsForSessionAsync(sessionId);
        if (bookings.Any(x => x.MemberId == memberId)) throw new ConflictException("Üye bu derse zaten kayıtlı.");
        if ((await repository.GetWaitlistAsync(sessionId)).Contains(memberId))
            throw new ConflictException("Üye zaten bekleme listesinde.");
        var capacity = await CapacityAsync(session);
        if (capacity is null || bookings.Count < capacity)
            throw new ConflictException("Derste boş yer var; üyeyi doğrudan derse ekleyin.");
        await repository.AddToWaitlistAsync(sessionId, memberId);
        return await GetAsync(sessionId);
    }

    public async Task RemoveAsync(int sessionId, int memberId)
    {
        await GetSessionAsync(sessionId);
        if (!(await repository.GetWaitlistAsync(sessionId)).Contains(memberId))
            throw new KeyNotFoundException("Üye bekleme listesinde değil.");
        await repository.RemoveFromWaitlistAsync(sessionId, memberId);
    }

    // Yer varsa sıradaki üyeler derse alınır. Ders türünden çıkmış veya o saatte dersi olan üye sırada bekler.
    public async Task PromoteAsync(int sessionId)
    {
        if (!repository.HasWaitlist) return;
        var session = await repository.GetSessionAsync(sessionId);
        if (session is null || session.HasStarted(clock.Now)) return;
        var waiting = await repository.GetWaitlistAsync(sessionId);
        if (waiting.Count == 0) return;
        var capacity = await CapacityAsync(session);
        var count = (await repository.GetBookingsForSessionAsync(sessionId)).Count;
        foreach (var memberId in waiting)
        {
            if (capacity is not null && count >= capacity) return;
            if (!(await repository.GetEnrollmentsAsync(memberId)).Any(x => x.LessonTypeId == session.LessonTypeId)) continue;
            if ((await repository.GetSessionsForMemberAsync(memberId)).Any(session.Overlaps)) continue;
            await repository.AddBookingAsync(new SessionBooking(sessionId, memberId));
            await repository.RemoveFromWaitlistAsync(sessionId, memberId);
            count++;
        }
    }

    private async Task<Session> GetSessionAsync(int id) =>
        await repository.GetSessionAsync(id) ?? throw new KeyNotFoundException("Oturum bulunamadı.");

    private async Task<int?> CapacityAsync(Session session) =>
        (await repository.GetRoomsAsync()).FirstOrDefault(x => x.Id == session.RoomId)?.Capacity;
}
