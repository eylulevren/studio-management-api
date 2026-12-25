using System.Globalization;
using StudioManagement.Models;
using StudioManagement.Services;

namespace StudioManagement.Repositories;

// Veritabanı olmadan çalışabilmek için örnek kayıtları uygulama belleğinde tutar.
// [Armanio] Örnek veri dans kursuna göre değiştirildi; yeni CRUD, katılım ve rapor metotları eklendi.
public class MockStudioRepository : IStudioRepository
{
    private readonly object gate = new();
    private readonly List<Room> rooms =
        [new(1, "Sala Aurora", 20), new(2, "Sala Lirica", 15), new(3, "Sala Ritmo", 12), new(4, "Sala Notturna", 10)];
    private readonly List<Trainer> trainers =
    [
        new(1, "Selin Aras", 750), new(2, "Kerem Demir", 700), new(3, "Defne Uslu", 800),
        new(4, "Bora Kaya", 650), new(5, "Ayla Tunç", 720)
    ];
    private readonly List<TrainerFee> trainerFees;
    private readonly List<ArchivedPayment> archivedPayments = [];
    private readonly List<LessonType> lessonTypes =
    [
        new(1, "Klasik Bale"), new(2, "Modern Dans"), new(3, "Salsa"),
        new(4, "Arjantin Tangosu"), new(5, "Hip Hop"), new(6, "Latin Dansları")
    ];
    // "Deniz Kara" bilerek iki kez var: aynı adlı üyelerden yalnızca seçilenin silindiği gösterilir.
    private static readonly string[] memberNames =
    [
        "Zeynep Aydın", "Mert Yılmaz", "Elif Şahin", "Can Öztürk", "Ece Koç", "Arda Çelik",
        "Deniz Kara", "Deniz Kara", "İpek Arslan", "Kaan Polat", "Nehir Doğan", "Ozan Er"
    ];
    private readonly List<Member> members = memberNames
        .Select((name, index) => new Member(index + 1, name, index % 3 == 0 ? 2200 : index % 3 == 1 ? 1800 : 1500)).ToList();
    private readonly List<Enrollment> enrollments = Enumerable.Range(1, 12)
        .SelectMany(id => new[] { new Enrollment(id, (id - 1) % 6 + 1), new Enrollment(id, id % 6 + 1) })
        .Where(x => x.MemberId % 2 == 0 || x.LessonTypeId == (x.MemberId - 1) % 6 + 1).ToList();
    private readonly List<Session> sessions;
    private readonly List<SessionBooking> bookings;
    private readonly List<MembershipDue> dues;
    private int nextRoomId = 5, nextTrainerId = 6, nextLessonTypeId = 7, nextSessionId = 12, nextMemberId = 13;
    private readonly StudioClock clock;
    private readonly bool dailyDemoDates;
    private readonly DateOnly seedDate;

    public MockStudioRepository(StudioClock clock, bool dailyDemoDates = false)
    {
        this.clock = clock;
        this.dailyDemoDates = dailyDemoDates;
        var today = clock.Today;
        seedDate = today;
        trainerFees = trainers.Select(x => new TrainerFee(x.Id, new DateOnly(2000, 1, 1), x.HourlyFee)).ToList();
        sessions = [
            new(1, today, new TimeOnly(9, 0), 1, 1, 1),
            new(2, today, new TimeOnly(11, 0), 2, 2, 2),
            new(3, today, new TimeOnly(14, 30), 3, 3, 4),
            new(4, today, new TimeOnly(17, 0), 4, 4, 5),
            new(5, today, new TimeOnly(19, 30), 5, 3, 3),
            new(6, today.AddDays(-1), new TimeOnly(18, 0), 6, 1, 4),
            new(7, today.AddDays(-2), new TimeOnly(17, 0), 5, 3, 3),
            new(8, today.AddDays(1), new TimeOnly(10, 0), 1, 1, 1),
            new(9, today.AddDays(1), new TimeOnly(18, 30), 3, 3, 4),
            new(10, today.AddDays(2), new TimeOnly(19, 0), 2, 2, 2),
            new(11, today.AddDays(3), new TimeOnly(20, 0), 4, 4, 5)
        ];
        bookings = [new(1, 1), new(1, 7), new(2, 2), new(2, 8), new(3, 3), new(3, 9), new(4, 4), new(5, 5), new(5, 11), new(8, 1)];

        // Bu ay: bir kısmı ödendi (farklı günlerde), bir kısmı bekliyor. Geçen ay: ikisi hariç ödendi.
        var period = today.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var previous = today.AddMonths(-1);
        var previousPeriod = previous.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        DateOnly ThisMonth(int day) => new(today.Year, today.Month, Math.Min(day, today.Day));
        dues = members.Take(8).Select(m => new MembershipDue(m.Id, period, m.MonthlyFee, m.Id <= 5,
                m.Id <= 5 ? ThisMonth(m.Id * 4) : null))
            // [Armanio] Geçen ayın 7 ve 8 numaralı aidatları ödenmedi: Genel Bakış'ta gecikmiş aidat uyarısı çıkar.
            .Concat(members.Take(8).Select(m => new MembershipDue(m.Id, previousPeriod, m.MonthlyFee, m.Id <= 6,
                m.Id <= 6 ? new DateOnly(previous.Year, previous.Month, Math.Min(m.Id * 3, 28)) : null)))
            .ToList();
    }

    // Kopya listeler ve değiştirilemez record'lar, verinin dışarıdan değiştirilmesini önler.

    // Salon
    public Task<IReadOnlyList<Room>> GetRoomsAsync() { lock (gate) return Task.FromResult<IReadOnlyList<Room>>(rooms.ToArray()); }
    public Task<Room> AddRoomAsync(string name, int? capacity) { lock (gate) { var room = new Room(nextRoomId++, name, capacity); rooms.Add(room); return Task.FromResult<Room>(room); } }
    public Task UpdateRoomAsync(Room room) { lock (gate) rooms[IndexOf(rooms, x => x.Id == room.Id)] = room; return Task.CompletedTask; }
    public Task DeleteRoomAsync(int id) { lock (gate) rooms.RemoveAt(IndexOf(rooms, x => x.Id == id)); return Task.CompletedTask; }

    // Eğitmen
    public Task<IReadOnlyList<Trainer>> GetTrainersAsync() { lock (gate) return Task.FromResult<IReadOnlyList<Trainer>>(trainers.ToArray()); }
    public Task<Trainer?> GetTrainerAsync(int id) { lock (gate) return Task.FromResult<Trainer?>(trainers.Find(x => x.Id == id)); }
    public Task<IReadOnlyList<TrainerFee>> GetTrainerFeesAsync() { lock (gate) return Task.FromResult<IReadOnlyList<TrainerFee>>(trainerFees.ToArray()); }
    public Task<Trainer> AddTrainerAsync(string name, decimal hourlyFee, DateOnly feeFrom)
    {
        lock (gate)
        {
            var trainer = new Trainer(nextTrainerId++, name, hourlyFee);
            trainers.Add(trainer);
            trainerFees.Add(new TrainerFee(trainer.Id, feeFrom, hourlyFee));
            return Task.FromResult<Trainer>(trainer);
        }
    }
    public Task UpdateTrainerAsync(Trainer trainer, DateOnly feeFrom)
    {
        lock (gate)
        {
            trainers[IndexOf(trainers, x => x.Id == trainer.Id)] = trainer;
            trainerFees.RemoveAll(x => x.TrainerId == trainer.Id && x.EffectiveFrom == feeFrom);
            trainerFees.Add(new TrainerFee(trainer.Id, feeFrom, trainer.HourlyFee));
        }
        return Task.CompletedTask;
    }
    public Task DeleteTrainerAsync(int id)
    {
        lock (gate)
        {
            trainers.RemoveAt(IndexOf(trainers, x => x.Id == id));
            trainerFees.RemoveAll(x => x.TrainerId == id);
        }
        return Task.CompletedTask;
    }

    // Ders türü
    public Task<IReadOnlyList<LessonType>> GetLessonTypesAsync() { lock (gate) return Task.FromResult<IReadOnlyList<LessonType>>(lessonTypes.ToArray()); }
    public Task<LessonType> AddLessonTypeAsync(string name)
    {
        lock (gate) { var lesson = new LessonType(nextLessonTypeId++, name); lessonTypes.Add(lesson); return Task.FromResult<LessonType>(lesson); }
    }
    public Task UpdateLessonTypeAsync(LessonType lessonType) { lock (gate) lessonTypes[IndexOf(lessonTypes, x => x.Id == lessonType.Id)] = lessonType; return Task.CompletedTask; }
    public Task DeleteLessonTypeAsync(int id) { lock (gate) lessonTypes.RemoveAt(IndexOf(lessonTypes, x => x.Id == id)); return Task.CompletedTask; }
    public Task<int> CountEnrollmentsForLessonTypeAsync(int lessonTypeId) { lock (gate) return Task.FromResult<int>(enrollments.Count(x => x.LessonTypeId == lessonTypeId)); }

    public Task<Catalog> GetCatalogAsync() { lock (gate) return Task.FromResult<Catalog>(new Catalog(rooms.ToArray(), trainers.ToArray(), lessonTypes.ToArray())); }
    public Task<SummaryCounts> GetSummaryCountsAsync() { lock (gate) return Task.FromResult<SummaryCounts>(new SummaryCounts(rooms.Count, members.Count, trainers.Count)); }

    // Ders programı
    public Task<IReadOnlyList<SessionDetail>> GetSessionDetailsAsync(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<SessionDetail>>(ShiftedSessions()
            .Where(x => (from is null || x.Date >= from) && (to is null || x.Date <= to)
                && (roomId is null || x.RoomId == roomId) && (id is null || x.Id == id))
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id)
            .Select(x => new SessionDetail(x, lessonTypes.Find(l => l.Id == x.LessonTypeId)!.Name,
                rooms.Find(r => r.Id == x.RoomId)!.Name, trainers.Find(t => t.Id == x.TrainerId)!.Name))
            .ToArray());
    }
    public Task AddSessionsWithBookingsAsync(IReadOnlyList<NewSession> items)
    {
        lock (gate)
            foreach (var (session, memberIds) in items)
            {
                var saved = session with { Id = nextSessionId++ };
                sessions.Add(saved);
                bookings.AddRange(memberIds.Select(member => new SessionBooking(saved.Id, member)));
            }
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<Session>> GetSessionsAsync(DateOnly? date = null, int? roomId = null)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<Session>>(ShiftedSessions()
            .Where(x => (!date.HasValue || x.Date == date) && (!roomId.HasValue || x.RoomId == roomId))
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id).ToArray());
    }
    public Task<IReadOnlyList<Session>> GetSessionsBetweenAsync(DateOnly from, DateOnly to)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<Session>>(ShiftedSessions().Where(x => x.Date >= from && x.Date <= to)
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id).ToArray());
    }
    public Task<IReadOnlyList<Session>> GetSessionsForMemberAsync(int memberId)
    {
        lock (gate)
        {
            var ids = bookings.Where(x => x.MemberId == memberId).Select(x => x.SessionId).ToHashSet();
            return Task.FromResult<IReadOnlyList<Session>>(sessions.Where(x => ids.Contains(x.Id)).ToArray());
        }
    }
    public Task<Session?> GetSessionAsync(int id) { lock (gate) return Task.FromResult<Session?>(sessions.Find(x => x.Id == id)); }
    public Task<Session> AddSessionAsync(Session session)
    {
        lock (gate) { var saved = session with { Id = nextSessionId++ }; sessions.Add(saved); return Task.FromResult<Session>(saved); }
    }
    public Task UpdateSessionAsync(Session session) { lock (gate) sessions[IndexOf(sessions, x => x.Id == session.Id)] = session; return Task.CompletedTask; }
    public Task DeleteSessionAsync(int id)
    {
        lock (gate)
        {
            sessions.RemoveAt(IndexOf(sessions, x => x.Id == id));
            bookings.RemoveAll(x => x.SessionId == id);
            waitlist.RemoveAll(x => x.SessionId == id);
        }
        return Task.CompletedTask;
    }
    public Task<int> CountSessionsAsync(int? roomId = null, int? trainerId = null, int? lessonTypeId = null)
    {
        lock (gate) return Task.FromResult<int>(sessions.Count(x => (roomId is null || x.RoomId == roomId)
            && (trainerId is null || x.TrainerId == trainerId) && (lessonTypeId is null || x.LessonTypeId == lessonTypeId)));
    }

    // Üye ve aylık aidat tutarı
    public Task<IReadOnlyList<Member>> GetMembersAsync() { lock (gate) return Task.FromResult<IReadOnlyList<Member>>(members.ToArray()); }
    public Task<Member?> GetMemberAsync(int id) { lock (gate) return Task.FromResult<Member?>(members.Find(x => x.Id == id)); }
    public Task<Member> AddMemberAsync(string name, decimal monthlyFee, string? phone, string? email)
    {
        lock (gate) { var member = new Member(nextMemberId++, name, monthlyFee, phone, email); members.Add(member); return Task.FromResult<Member>(member); }
    }
    public Task UpdateMemberAsync(Member member) { lock (gate) members[IndexOf(members, x => x.Id == member.Id)] = member; return Task.CompletedTask; }
    public Task UpdateMonthlyFeeAsync(int id, decimal amount)
    {
        lock (gate) { var index = IndexOf(members, x => x.Id == id); members[index] = members[index] with { MonthlyFee = amount }; }
        return Task.CompletedTask;
    }
    public Task DeleteMemberAsync(int id)
    {
        lock (gate)
        {
            // Ad değil kimlik kullanılır: aynı adlı diğer üye etkilenmez.
            members.RemoveAt(IndexOf(members, x => x.Id == id));
            enrollments.RemoveAll(x => x.MemberId == id);
            bookings.RemoveAll(x => x.MemberId == id);
            waitlist.RemoveAll(x => x.MemberId == id);
            // Ödenmiş aidatlar adsız saklanır; geçmiş tahsilat raporu azalmaz.
            archivedPayments.AddRange(dues.Where(x => x.MemberId == id && x.IsPaid)
                .Select(x => new ArchivedPayment(x.Period, x.Amount, x.PaidAt!.Value)));
            dues.RemoveAll(x => x.MemberId == id);
        }
        return Task.CompletedTask;
    }

    // Üye ders türü kayıtları
    public Task<IReadOnlyList<Enrollment>> GetEnrollmentsAsync(int memberId)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<Enrollment>>(enrollments.Where(x => x.MemberId == memberId).OrderBy(x => x.LessonTypeId).ToArray());
    }
    public Task<IReadOnlyList<int>> GetEnrolledMemberIdsAsync(int lessonTypeId)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<int>>(enrollments.Where(x => x.LessonTypeId == lessonTypeId).Select(x => x.MemberId).ToArray());
    }
    public Task ReplaceEnrollmentsAsync(int memberId, IReadOnlyList<int> lessonTypeIds)
    {
        lock (gate)
        {
            enrollments.RemoveAll(x => x.MemberId == memberId);
            enrollments.AddRange(lessonTypeIds.Select(id => new Enrollment(memberId, id)));
        }
        return Task.CompletedTask;
    }

    // Üye–oturum katılım kayıtları
    public Task<IReadOnlyList<SessionBooking>> GetBookingsForMemberAsync(int memberId) { lock (gate) return Task.FromResult<IReadOnlyList<SessionBooking>>(bookings.Where(x => x.MemberId == memberId).ToArray()); }
    public Task<IReadOnlyList<SessionBooking>> GetBookingsForSessionAsync(int sessionId) { lock (gate) return Task.FromResult<IReadOnlyList<SessionBooking>>(bookings.Where(x => x.SessionId == sessionId).ToArray()); }
    public Task AddBookingAsync(SessionBooking booking) { lock (gate) bookings.Add(booking); return Task.CompletedTask; }
    public Task DeleteBookingAsync(int sessionId, int memberId)
    {
        lock (gate) if (bookings.RemoveAll(x => x.SessionId == sessionId && x.MemberId == memberId) == 0)
            throw new KeyNotFoundException("Katılım kaydı bulunamadı.");
        return Task.CompletedTask;
    }

    public Task SetAttendanceAsync(int sessionId, int memberId, bool? attended)
    {
        lock (gate) bookings[IndexOf(bookings, x => x.SessionId == sessionId && x.MemberId == memberId)] =
            new SessionBooking(sessionId, memberId, attended);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<SessionBooking>> GetBookingsBetweenAsync(DateOnly from, DateOnly to)
    {
        lock (gate)
        {
            var ids = ShiftedSessions().Where(x => x.Date >= from && x.Date <= to).Select(x => x.Id).ToHashSet();
            return Task.FromResult<IReadOnlyList<SessionBooking>>(bookings.Where(x => ids.Contains(x.SessionId)).ToArray());
        }
    }

    // Aylık ödeme kayıtları
    public Task<MembershipDue?> GetDueAsync(int memberId, string period)
    {
        lock (gate) return Task.FromResult<MembershipDue?>(dues.Find(x => x.MemberId == memberId && x.Period == period));
    }
    public Task SaveDueAsync(MembershipDue due)
    {
        lock (gate)
        {
            dues.RemoveAll(x => x.MemberId == due.MemberId && x.Period == due.Period);
            dues.Add(due);
        }
        return Task.CompletedTask;
    }
    public Task<int> AddMissingDuesAsync(string period)
    {
        lock (gate)
        {
            var added = members.Where(m => m.MonthlyFee > 0 && !dues.Any(d => d.MemberId == m.Id && d.Period == period))
                .Select(m => new MembershipDue(m.Id, period, m.MonthlyFee, false)).ToArray();
            dues.AddRange(added);
            return Task.FromResult<int>(added.Length);
        }
    }
    public Task DeleteDueAsync(int memberId, string period)
    {
        lock (gate) if (dues.RemoveAll(x => x.MemberId == memberId && x.Period == period) == 0)
            throw new KeyNotFoundException("Aidat kaydı bulunamadı.");
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<DueRecord>> GetDuesAsync(string? period, int? memberId, bool? isPaid)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<DueRecord>>(dues
            .Where(x => (period is null || x.Period == period) && (memberId is null || x.MemberId == memberId)
                && (isPaid is null || x.IsPaid == isPaid))
            .Join(members, d => d.MemberId, m => m.Id, (d, m) => new DueRecord(d.MemberId, m.Name, d.Period, d.Amount, d.IsPaid, d.PaidAt))
            .OrderByDescending(x => x.Period).ThenBy(x => x.MemberName).ThenBy(x => x.MemberId).ToArray());
    }

    // Rapor
    public Task<CollectionTotals> GetCollectionTotalsAsync(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods)
    {
        lock (gate)
        {
            var paid = Payments().Where(x => x.PaidAt >= from && x.PaidAt <= to).ToArray();
            var pending = dues.Where(x => !x.IsPaid && pendingPeriods.Contains(x.Period)).ToArray();
            var periodPaid = Payments().Where(x => pendingPeriods.Contains(x.Period)).Sum(x => x.Amount);
            return Task.FromResult<CollectionTotals>(new CollectionTotals(paid.Sum(x => x.Amount), paid.Length, pending.Sum(x => x.Amount), pending.Length, periodPaid));
        }
    }
    public Task<IReadOnlyList<DailyCollection>> GetDailyCollectionsAsync(DateOnly from, DateOnly to)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<DailyCollection>>(Payments().Where(x => x.PaidAt >= from && x.PaidAt <= to)
            .GroupBy(x => x.PaidAt).Select(g => new DailyCollection(g.Key, g.Sum(x => x.Amount)))
            .OrderBy(x => x.Date).ToArray());
    }

    // [Armanio] Bekleme listesi: liste sırası eklenme sırasıdır.
    private readonly List<(int SessionId, int MemberId)> waitlist = [];
    public bool HasWaitlist => true;
    public Task<IReadOnlyList<int>> GetWaitlistAsync(int sessionId)
    {
        lock (gate) return Task.FromResult<IReadOnlyList<int>>(waitlist.Where(x => x.SessionId == sessionId).Select(x => x.MemberId).ToArray());
    }
    public Task AddToWaitlistAsync(int sessionId, int memberId)
    {
        lock (gate) waitlist.Add((sessionId, memberId));
        return Task.CompletedTask;
    }
    public Task RemoveFromWaitlistAsync(int sessionId, int memberId)
    {
        lock (gate) waitlist.RemoveAll(x => x.SessionId == sessionId && x.MemberId == memberId);
        return Task.CompletedTask;
    }

    // Mevcut üyelerin ödenmiş aidatları + silinen üyelerin arşivlenmiş ödemeleri.
    private IEnumerable<ArchivedPayment> Payments() => dues.Where(x => x.IsPaid)
        .Select(x => new ArchivedPayment(x.Period, x.Amount, x.PaidAt!.Value)).Concat(archivedPayments);

    // Public demoda örnek oturum tarihleri her gün bugüne göre kaydırılır.
    private IEnumerable<Session> ShiftedSessions() => sessions.Select(x => dailyDemoDates
        ? x with { Date = clock.Today.AddDays(x.Date.DayNumber - seedDate.DayNumber) } : x);

    private static int IndexOf<T>(List<T> list, Predicate<T> match)
    {
        var index = list.FindIndex(match);
        return index >= 0 ? index : throw new KeyNotFoundException("Kayıt bulunamadı.");
    }
}
