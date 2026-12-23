using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Üyenin seçili ders türlerini listeler ve yeni seçimlerin geçerliliğini kontrol eder.
// [Armanio] Üyenin belirli oturumlara katılım kayıtlarını (ekle / yanlış kaydı kaldır) da yönetir.
public class MemberLessonService(IStudioRepository repository, MemberService members, SessionService sessions, StudioClock clock)
{
    public MemberLessonsDto GetLessons(int id)
    {
        members.GetRequiredMember(id);
        var ids = repository.GetEnrollments(id).Select(x => x.LessonTypeId).ToHashSet();
        var lessons = repository.GetLessonTypes().Where(x => ids.Contains(x.Id))
            .Select(x => new LookupDto(x.Id, x.Name)).ToArray();
        return new MemberLessonsDto(id, lessons);
    }

    public MemberLessonsDto UpdateLessons(int id, MemberLessonsRequest request)
    {
        members.GetRequiredMember(id);
        var ids = request.LessonTypeIds ?? throw new ValidationException("lessonTypeIds dizisi zorunludur.");
        if (ids.Distinct().Count() != ids.Length)
            throw new ValidationException("Aynı ders türü birden fazla kez seçilemez.");
        var validIds = repository.GetLessonTypes().Select(x => x.Id).ToHashSet();
        if (ids.Any(x => !validIds.Contains(x))) throw new ValidationException("Seçilen ders türlerinden biri mevcut değil.");
        // [Armanio] Kaldırılan türde yaklaşan oturum kaydı varsa üye derste kayıtlı kalmasın diye işlem durur.
        // Yapılmış dersler geçmiş kaydıdır, engel olmaz.
        var kept = ids.ToHashSet();
        var removed = repository.GetEnrollments(id).Select(x => x.LessonTypeId).Where(x => !kept.Contains(x)).ToHashSet();
        var upcoming = BookedSessions(id).Count(x => removed.Contains(x.LessonTypeId) && !x.HasStarted(clock.Now));
        if (upcoming > 0)
            throw new ConflictException($"Üye, kaldırılan ders türünde {upcoming} yaklaşan oturuma kayıtlı. Önce Oturum katılımları bölümünden bu kayıtları kaldırın.");
        // Yeni liste eski seçimlerin yerini alır. Boş liste tüm seçimleri kaldırır.
        repository.ReplaceEnrollments(id, ids);
        return GetLessons(id);
    }

    // [Armanio] Üyenin katıldığı oturumlar, tarih ve saate göre sıralı.
    public IReadOnlyList<MemberSessionDto> GetSessions(int id)
    {
        members.GetRequiredMember(id);
        var booked = BookedSessions(id)
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ToArray();
        return sessions.ToDtos(booked)
            .Select(x => new MemberSessionDto(x.Id, x.Date, x.Time, x.Lesson, x.Room, x.Trainer)).ToArray();
    }

    public IReadOnlyList<MemberSessionDto> AddSession(int id, MemberSessionRequest request)
    {
        members.GetRequiredMember(id);
        var session = repository.GetSession(request.SessionId)
            ?? throw new ValidationException("Seçilen oturum mevcut değil.");
        if (!repository.GetEnrollments(id).Any(x => x.LessonTypeId == session.LessonTypeId))
            throw new ValidationException("Üye bu oturumun ders türüne kayıtlı değil. Önce ders türünü üyenin derslerine ekleyin.");
        if (repository.GetBookingsForMember(id).Any(x => x.SessionId == request.SessionId))
            throw new ConflictException("Üye bu oturuma zaten kayıtlı.");
        // [Armanio] Üye aynı anda iki derste olamaz.
        if (BookedSessions(id).FirstOrDefault(session.Overlaps) is { } other)
            throw new ConflictException($"Üyenin bu saatle çakışan başka bir dersi var ({other.Date:dd.MM.yyyy} {other.Time:HH\\.mm}). Her ders 1 saat sürer.");
        // [Armanio] Salon kontenjanı dolduysa üye eklenmez.
        var capacity = repository.GetRooms().FirstOrDefault(x => x.Id == session.RoomId)?.Capacity;
        if (capacity is not null && repository.GetBookingsForSession(session.Id).Count >= capacity)
            throw new ConflictException($"Bu ders dolu: salon kontenjanı {capacity} kişi.");
        repository.AddBooking(new SessionBooking(request.SessionId, id));
        return GetSessions(id);
    }

    private IReadOnlyList<Session> BookedSessions(int id) => repository.GetSessionsForMember(id);

    // Yanlış üye–oturum kaydı kaldırılır; üye, oturum ve diğer kayıtlar olduğu gibi kalır.
    public void RemoveSession(int id, int sessionId)
    {
        members.GetRequiredMember(id);
        repository.DeleteBooking(sessionId, id);
    }
}
