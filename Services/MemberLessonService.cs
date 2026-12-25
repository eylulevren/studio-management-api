using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Üyenin seçili ders türlerini listeler ve yeni seçimlerin geçerliliğini kontrol eder.
// [Armanio] Üyenin belirli oturumlara katılım kayıtlarını (ekle / yanlış kaydı kaldır) da yönetir.
public class MemberLessonService(IStudioRepository repository, MemberService members, SessionService sessions, StudioClock clock, WaitlistService waitlist)
{
    public async Task<MemberLessonsDto> GetLessonsAsync(int id)
    {
        await members.GetRequiredMemberAsync(id);
        var ids = (await repository.GetEnrollmentsAsync(id)).Select(x => x.LessonTypeId).ToHashSet();
        var lessons = (await repository.GetLessonTypesAsync()).Where(x => ids.Contains(x.Id))
            .Select(x => new LookupDto(x.Id, x.Name)).ToArray();
        return new MemberLessonsDto(id, lessons);
    }

    public async Task<MemberLessonsDto> UpdateLessonsAsync(int id, MemberLessonsRequest request)
    {
        await members.GetRequiredMemberAsync(id);
        var ids = request.LessonTypeIds ?? throw new ValidationException("lessonTypeIds dizisi zorunludur.");
        if (ids.Distinct().Count() != ids.Length)
            throw new ValidationException("Aynı ders türü birden fazla kez seçilemez.");
        var validIds = (await repository.GetLessonTypesAsync()).Select(x => x.Id).ToHashSet();
        if (ids.Any(x => !validIds.Contains(x))) throw new ValidationException("Seçilen ders türlerinden biri mevcut değil.");
        // [Armanio] Kaldırılan türde yaklaşan oturum kaydı varsa üye derste kayıtlı kalmasın diye işlem durur.
        // Yapılmış dersler geçmiş kaydıdır, engel olmaz.
        var kept = ids.ToHashSet();
        var removed = (await repository.GetEnrollmentsAsync(id)).Select(x => x.LessonTypeId).Where(x => !kept.Contains(x)).ToHashSet();
        var upcoming = (await repository.GetSessionsForMemberAsync(id)).Count(x => removed.Contains(x.LessonTypeId) && !x.HasStarted(clock.Now));
        if (upcoming > 0)
            throw new ConflictException($"Üye, kaldırılan ders türünde {upcoming} yaklaşan oturuma kayıtlı. Önce Oturum katılımları bölümünden bu kayıtları kaldırın.");
        // Yeni liste eski seçimlerin yerini alır. Boş liste tüm seçimleri kaldırır.
        await repository.ReplaceEnrollmentsAsync(id, ids);
        return await GetLessonsAsync(id);
    }

    // [Armanio] Üyenin katıldığı oturumlar, tarih ve saate göre sıralı.
    public async Task<IReadOnlyList<MemberSessionDto>> GetSessionsAsync(int id)
    {
        await members.GetRequiredMemberAsync(id);
        var booked = (await repository.GetSessionsForMemberAsync(id))
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ToArray();
        return (await sessions.ToDtosAsync(booked))
            .Select(x => new MemberSessionDto(x.Id, x.Date, x.Time, x.Lesson, x.Room, x.Trainer)).ToArray();
    }

    public async Task<IReadOnlyList<MemberSessionDto>> AddSessionAsync(int id, MemberSessionRequest request)
    {
        await members.GetRequiredMemberAsync(id);
        var session = await repository.GetSessionAsync(request.SessionId)
            ?? throw new ValidationException("Seçilen oturum mevcut değil.");
        if (!(await repository.GetEnrollmentsAsync(id)).Any(x => x.LessonTypeId == session.LessonTypeId))
            throw new ValidationException("Üye bu oturumun ders türüne kayıtlı değil. Önce ders türünü üyenin derslerine ekleyin.");
        if ((await repository.GetBookingsForMemberAsync(id)).Any(x => x.SessionId == request.SessionId))
            throw new ConflictException("Üye bu oturuma zaten kayıtlı.");
        // [Armanio] Üye aynı anda iki derste olamaz.
        if ((await repository.GetSessionsForMemberAsync(id)).FirstOrDefault(session.Overlaps) is { } other)
            throw new ConflictException($"Üyenin bu saatle çakışan başka bir dersi var ({other.Date:dd.MM.yyyy} {other.Time:HH\\.mm}). Her ders 1 saat sürer.");
        // [Armanio] Salon kontenjanı dolduysa üye eklenmez.
        var capacity = (await repository.GetRoomsAsync()).FirstOrDefault(x => x.Id == session.RoomId)?.Capacity;
        if (capacity is not null && (await repository.GetBookingsForSessionAsync(session.Id)).Count >= capacity)
            throw new ConflictException($"Bu ders dolu: salon kontenjanı {capacity} kişi. Üyeyi Yoklama ekranından bekleme listesine yazabilirsiniz.");
        await repository.AddBookingAsync(new SessionBooking(request.SessionId, id));
        await repository.RemoveFromWaitlistAsync(request.SessionId, id);
        return await GetSessionsAsync(id);
    }

    // Yanlış üye–oturum kaydı kaldırılır; üye, oturum ve diğer kayıtlar olduğu gibi kalır.
    public async Task RemoveSessionAsync(int id, int sessionId)
    {
        await members.GetRequiredMemberAsync(id);
        await repository.DeleteBookingAsync(sessionId, id);
        await waitlist.PromoteAsync(sessionId);
    }
}
