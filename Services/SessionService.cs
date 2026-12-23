using System.ComponentModel.DataAnnotations;
using System.Globalization;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Programı filtreler, yeni oturumun tarihini ve ilişkili kayıtlarını doğrular.
public class SessionService(IStudioRepository repository, StudioClock clock)
{
    public IReadOnlyList<TodaySessionDto> GetToday()
    {
        var today = clock.Today;
        return repository.GetSessionDetails(today, today)
            .Select(x => new TodaySessionDto(x.Session.Id, Clock(x.Session), x.Lesson, x.Room, x.Trainer))
            .ToArray();
    }

    public IReadOnlyList<SessionDto> GetSessions(DateOnly? date, int? roomId)
    {
        if (roomId.HasValue && roomId <= 0)
            throw new ValidationException("Salon kimliği pozitif olmalıdır.");
        var found = repository.GetSessionDetails(date, date, roomId);
        // Salonun varlığı yalnızca sonuç boşsa sorulur.
        if (found.Count == 0 && roomId.HasValue && !repository.GetRooms().Any(x => x.Id == roomId))
            throw new KeyNotFoundException("Salon bulunamadı.");
        return found.Select(ToDto).ToArray();
    }

    // [Armanio] Haftalık takvim: verilen günün haftası (Pazartesi–Pazar) tek istekte döner.
    public WeeklySessionsDto GetWeek(DateOnly? date)
    {
        var monday = Monday(InputRules.Date(date ?? clock.Today));
        var sunday = monday.AddDays(6);
        return new WeeklySessionsDto(monday, sunday, repository.GetSessionDetails(monday, sunday).Select(ToDto).ToArray());
    }

    // [Armanio] Bir haftanın programını başka haftaya kopyalar. Başlama saati geçmiş, zaten var olan veya
    // çakışan dersler atlanır ve nedeniyle döner; diğerleri tek transaction'da eklenir.
    public CopyWeekDto CopyWeek(CopyWeekRequest request)
    {
        if (request.From is null || request.To is null)
            throw new ValidationException("Kaynak ve hedef hafta zorunludur (yyyy-MM-dd).");
        var source = Monday(InputRules.Date(request.From.Value));
        var target = Monday(InputRules.Date(request.To.Value));
        if (source == target) throw new ValidationException("Kaynak ve hedef hafta aynı olamaz.");
        var originals = repository.GetSessionDetails(source, source.AddDays(6));
        if (originals.Count == 0) throw new ValidationException("Kaynak haftada kopyalanacak oturum yok.");

        // Komşu günler de okunur: gece yarısını aşan dersler çakışabilir.
        var (from, to) = (target.AddDays(-1), target.AddDays(7));
        var taken = repository.GetSessionsBetween(from, to).ToList();
        var sourceMembers = Enumerable.Empty<SessionBooking>().ToLookup(x => x.SessionId);
        var busy = new List<(int MemberId, Session Session)>();
        var enrolled = new Dictionary<int, HashSet<int>>();
        if (request.IncludeMembers)
        {
            sourceMembers = repository.GetBookingsBetween(source, source.AddDays(6)).ToLookup(x => x.SessionId);
            var byId = taken.ToDictionary(x => x.Id);
            busy.AddRange(repository.GetBookingsBetween(from, to)
                .Where(x => byId.ContainsKey(x.SessionId)).Select(x => (x.MemberId, byId[x.SessionId])));
        }

        var added = new List<NewSession>();
        var skipped = new List<SkippedSessionDto>();
        var (memberCount, skippedMembers) = (0, 0);
        var now = clock.Now;
        var capacities = repository.GetRooms().ToDictionary(x => x.Id, x => x.Capacity);
        foreach (var item in originals)
        {
            var copy = item.Session with { Id = 0, Date = item.Session.Date.AddDays(target.DayNumber - source.DayNumber) };
            var reason = copy.HasStarted(now) ? "Başlama saati geçmiş"
                : taken.Any(x => x.Date == copy.Date && x.Time == copy.Time && x.LessonTypeId == copy.LessonTypeId
                    && x.RoomId == copy.RoomId && x.TrainerId == copy.TrainerId) ? "Zaten programda"
                : taken.Any(x => x.RoomId == copy.RoomId && x.Overlaps(copy)) ? "Salon dolu"
                : taken.Any(x => x.TrainerId == copy.TrainerId && x.Overlaps(copy)) ? "Eğitmenin başka dersi var"
                : null;
            if (reason is not null)
            {
                skipped.Add(new SkippedSessionDto(copy.Date, Clock(copy), item.Lesson, item.Room, reason));
                continue;
            }
            var members = new List<int>();
            foreach (var booking in sourceMembers[item.Session.Id])
            {
                if (!enrolled.TryGetValue(copy.LessonTypeId, out var allowed))
                    enrolled[copy.LessonTypeId] = allowed = repository.GetEnrolledMemberIds(copy.LessonTypeId).ToHashSet();
                // Kontenjan dolduysa, üye ders türünden çıkmışsa veya o saatte başka dersi varsa eklenmez.
                if (members.Count >= capacities[copy.RoomId] || !allowed.Contains(booking.MemberId) || busy.Any(x => x.MemberId == booking.MemberId && x.Session.Overlaps(copy)))
                {
                    skippedMembers++;
                    continue;
                }
                members.Add(booking.MemberId);
                busy.Add((booking.MemberId, copy));
            }
            memberCount += members.Count;
            taken.Add(copy);
            added.Add(new NewSession(copy, members));
        }
        repository.AddSessionsWithBookings(added);
        return new CopyWeekDto(added.Count, memberCount, skippedMembers, skipped);
    }

    public SessionDto GetById(int id) => repository.GetSessionDetails(id: id) is [var found]
        ? ToDto(found) : throw new KeyNotFoundException("Oturum bulunamadı.");

    public SessionDto Create(SessionRequest request)
    {
        var session = ValidateAndMap(0, request);
        return GetById(repository.AddSession(session).Id);
    }

    public SessionDto Update(int id, SessionRequest request)
    {
        var existing = repository.GetSession(id) ?? throw new KeyNotFoundException("Oturum bulunamadı.");
        var session = ValidateAndMap(id, request);
        ValidateBookings(existing, session);
        repository.UpdateSession(session);
        return GetById(id);
    }

    // [Armanio] Oturum silinir; o oturuma ait katılım kayıtları da kalkar, üyeler korunur.
    public void Delete(int id)
    {
        if (repository.GetSession(id) is null) throw new KeyNotFoundException("Oturum bulunamadı.");
        repository.DeleteSession(id);
    }

    // [Armanio] Kayıtlı üyesi olan oturum değişirken üye kayıtları ve yoklama tutarlı kalmalıdır.
    private void ValidateBookings(Session existing, Session updated)
    {
        var moved = existing.StartsAt != updated.StartsAt;
        var typeChanged = existing.LessonTypeId != updated.LessonTypeId;
        var roomChanged = existing.RoomId != updated.RoomId;
        if (!moved && !typeChanged && !roomChanged) return;
        var bookings = repository.GetBookingsForSession(existing.Id);
        if (roomChanged && !updated.HasStarted(clock.Now))
        {
            var capacity = repository.GetRooms().FirstOrDefault(x => x.Id == updated.RoomId)?.Capacity;
            if (bookings.Count > capacity)
                throw new ConflictException($"Bu derste {bookings.Count} üye var; yeni salonun kontenjanı {capacity} kişi.");
        }
        if (typeChanged)
        {
            var enrolled = repository.GetEnrolledMemberIds(updated.LessonTypeId).ToHashSet();
            var count = bookings.Count(b => !enrolled.Contains(b.MemberId));
            if (count > 0)
                throw new ConflictException($"Bu oturuma kayıtlı {count} üye yeni ders türüne kayıtlı değil. Önce Ders Kayıtları'ndan bu türü üyelere ekleyin veya katılımlarını kaldırın.");
        }
        if (!moved) return;
        if (!updated.HasStarted(clock.Now) && bookings.Any(b => b.Attended == true))
            throw new ConflictException("Bu oturumda 'geldi' işaretli üyeler var; yapılmış ders ileri bir zamana taşınamaz. Yoklama yanlışsa önce işaretleri kaldırın.");
        if (bookings.Count == 0) return;
        // Üye başına ayrı sorgu atılmaz: yeni saatle kesişen oturumlar ve katılımcıları birer kez okunur.
        var (from, to) = (updated.Date.AddDays(-1), updated.Date.AddDays(1));
        var overlapping = repository.GetSessionsBetween(from, to)
            .Where(x => x.Id != existing.Id && x.Overlaps(updated)).Select(x => x.Id).ToHashSet();
        var busyMembers = repository.GetBookingsBetween(from, to)
            .Where(x => overlapping.Contains(x.SessionId)).Select(x => x.MemberId).ToHashSet();
        var busy = bookings.Count(b => busyMembers.Contains(b.MemberId));
        if (busy > 0)
            throw new ConflictException($"Bu oturuma kayıtlı {busy} üyenin yeni saatte başka bir dersi var.");
    }

    private Session ValidateAndMap(int id, SessionRequest request)
    {
        if (request.Date is null || request.Date == DateOnly.MinValue)
            throw new ValidationException("Geçerli bir tarih girin (yyyy-MM-dd).");
        InputRules.Date(request.Date.Value);
        if (!TimeOnly.TryParseExact(request.Time, "HH.mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new ValidationException("Saat HH.mm biçiminde olmalıdır; örnek: 17.00.");
        var catalog = repository.GetCatalog();
        if (!catalog.LessonTypes.Any(x => x.Id == request.LessonTypeId))
            throw new ValidationException("Seçilen ders türü mevcut değil.");
        if (!catalog.Rooms.Any(x => x.Id == request.RoomId))
            throw new ValidationException("Seçilen salon mevcut değil.");
        if (!catalog.Trainers.Any(x => x.Id == request.TrainerId))
            throw new ValidationException("Seçilen eğitmen mevcut değil.");
        var session = new Session(id, request.Date.Value, time, request.LessonTypeId, request.RoomId, request.TrainerId);
        // [Armanio] Dersler 1 saat sürer: aynı salon veya eğitmenin süresi kesişen ikinci oturumu olamaz.
        // Komşu günler de okunur, çünkü 23.30 dersi ertesi gün 00.30'da biter.
        var overlapping = repository.GetSessionsBetween(session.Date.AddDays(-1), session.Date.AddDays(1))
            .Where(x => x.Id != id && x.Overlaps(session)).ToArray();
        if (overlapping.FirstOrDefault(x => x.RoomId == session.RoomId) is { } room)
            throw new ConflictException($"Bu salonda saat {Clock(room)} için başka bir oturum var. Her ders 1 saat sürer; en az 1 saat ara bırakın.");
        if (overlapping.FirstOrDefault(x => x.TrainerId == session.TrainerId) is { } trainer)
            throw new ConflictException($"Bu eğitmenin saat {Clock(trainer)} için başka bir oturumu var. Her ders 1 saat sürer; en az 1 saat ara bırakın.");
        return session;
    }

    private static string Clock(Session session) => session.Time.ToString("HH.mm", CultureInfo.InvariantCulture);

    private static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static SessionDto ToDto(SessionDetail x) => new(x.Session.Id, x.Session.Date, Clock(x.Session),
        x.Session.LessonTypeId, x.Lesson, x.Session.RoomId, x.Room, x.Session.TrainerId, x.Trainer);

    // Oturum kimliklerle saklanır; ekranda ders, salon ve eğitmen adları da gerekir.
    // [Armanio] Adlar her oturum için ayrı sorgulanmaz; üç liste tek gidişte okunup sözlükten eşlenir.
    internal IReadOnlyList<SessionDto> ToDtos(IReadOnlyList<Session> sessions)
    {
        if (sessions.Count == 0) return [];
        var catalog = repository.GetCatalog();
        var lessons = catalog.LessonTypes.ToDictionary(x => x.Id, x => x.Name);
        var rooms = catalog.Rooms.ToDictionary(x => x.Id, x => x.Name);
        var trainers = catalog.Trainers.ToDictionary(x => x.Id, x => x.Name);
        return sessions.Select(s => ToDto(new SessionDetail(s, lessons[s.LessonTypeId], rooms[s.RoomId], trainers[s.TrainerId]))).ToArray();
    }
}
