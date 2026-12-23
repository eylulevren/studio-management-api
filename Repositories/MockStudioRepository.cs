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
    public IReadOnlyList<Room> GetRooms() { lock (gate) return rooms.ToArray(); }
    public Room AddRoom(string name, int? capacity) { lock (gate) { var room = new Room(nextRoomId++, name, capacity); rooms.Add(room); return room; } }
    public void UpdateRoom(Room room) { lock (gate) rooms[IndexOf(rooms, x => x.Id == room.Id)] = room; }
    public void DeleteRoom(int id) { lock (gate) rooms.RemoveAt(IndexOf(rooms, x => x.Id == id)); }

    // Eğitmen
    public IReadOnlyList<Trainer> GetTrainers() { lock (gate) return trainers.ToArray(); }
    public Trainer? GetTrainer(int id) { lock (gate) return trainers.Find(x => x.Id == id); }
    public IReadOnlyList<TrainerFee> GetTrainerFees() { lock (gate) return trainerFees.ToArray(); }
    public Trainer AddTrainer(string name, decimal hourlyFee, DateOnly feeFrom)
    {
        lock (gate)
        {
            var trainer = new Trainer(nextTrainerId++, name, hourlyFee);
            trainers.Add(trainer);
            trainerFees.Add(new TrainerFee(trainer.Id, feeFrom, hourlyFee));
            return trainer;
        }
    }
    public void UpdateTrainer(Trainer trainer, DateOnly feeFrom)
    {
        lock (gate)
        {
            trainers[IndexOf(trainers, x => x.Id == trainer.Id)] = trainer;
            trainerFees.RemoveAll(x => x.TrainerId == trainer.Id && x.EffectiveFrom == feeFrom);
            trainerFees.Add(new TrainerFee(trainer.Id, feeFrom, trainer.HourlyFee));
        }
    }
    public void DeleteTrainer(int id)
    {
        lock (gate)
        {
            trainers.RemoveAt(IndexOf(trainers, x => x.Id == id));
            trainerFees.RemoveAll(x => x.TrainerId == id);
        }
    }

    // Ders türü
    public IReadOnlyList<LessonType> GetLessonTypes() { lock (gate) return lessonTypes.ToArray(); }
    public LessonType AddLessonType(string name)
    {
        lock (gate) { var lesson = new LessonType(nextLessonTypeId++, name); lessonTypes.Add(lesson); return lesson; }
    }
    public void UpdateLessonType(LessonType lessonType) { lock (gate) lessonTypes[IndexOf(lessonTypes, x => x.Id == lessonType.Id)] = lessonType; }
    public void DeleteLessonType(int id) { lock (gate) lessonTypes.RemoveAt(IndexOf(lessonTypes, x => x.Id == id)); }
    public int CountEnrollmentsForLessonType(int lessonTypeId) { lock (gate) return enrollments.Count(x => x.LessonTypeId == lessonTypeId); }

    public Catalog GetCatalog() { lock (gate) return new Catalog(rooms.ToArray(), trainers.ToArray(), lessonTypes.ToArray()); }
    public SummaryCounts GetSummaryCounts() { lock (gate) return new SummaryCounts(rooms.Count, members.Count, trainers.Count); }

    // Ders programı
    public IReadOnlyList<SessionDetail> GetSessionDetails(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null)
    {
        lock (gate) return ShiftedSessions()
            .Where(x => (from is null || x.Date >= from) && (to is null || x.Date <= to)
                && (roomId is null || x.RoomId == roomId) && (id is null || x.Id == id))
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id)
            .Select(x => new SessionDetail(x, lessonTypes.Find(l => l.Id == x.LessonTypeId)!.Name,
                rooms.Find(r => r.Id == x.RoomId)!.Name, trainers.Find(t => t.Id == x.TrainerId)!.Name))
            .ToArray();
    }
    public void AddSessionsWithBookings(IReadOnlyList<NewSession> items)
    {
        lock (gate)
            foreach (var (session, memberIds) in items)
            {
                var saved = session with { Id = nextSessionId++ };
                sessions.Add(saved);
                bookings.AddRange(memberIds.Select(member => new SessionBooking(saved.Id, member)));
            }
    }
    public IReadOnlyList<Session> GetSessions(DateOnly? date = null, int? roomId = null)
    {
        lock (gate) return ShiftedSessions()
            .Where(x => (!date.HasValue || x.Date == date) && (!roomId.HasValue || x.RoomId == roomId))
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id).ToArray();
    }
    public IReadOnlyList<Session> GetSessionsBetween(DateOnly from, DateOnly to)
    {
        lock (gate) return ShiftedSessions().Where(x => x.Date >= from && x.Date <= to)
            .OrderBy(x => x.Date).ThenBy(x => x.Time).ThenBy(x => x.Id).ToArray();
    }
    public IReadOnlyList<Session> GetSessionsForMember(int memberId)
    {
        lock (gate)
        {
            var ids = bookings.Where(x => x.MemberId == memberId).Select(x => x.SessionId).ToHashSet();
            return sessions.Where(x => ids.Contains(x.Id)).ToArray();
        }
    }
    public Session? GetSession(int id) { lock (gate) return sessions.Find(x => x.Id == id); }
    public Session AddSession(Session session)
    {
        lock (gate) { var saved = session with { Id = nextSessionId++ }; sessions.Add(saved); return saved; }
    }
    public void UpdateSession(Session session) { lock (gate) sessions[IndexOf(sessions, x => x.Id == session.Id)] = session; }
    public void DeleteSession(int id)
    {
        lock (gate)
        {
            sessions.RemoveAt(IndexOf(sessions, x => x.Id == id));
            bookings.RemoveAll(x => x.SessionId == id);
        }
    }
    public int CountSessions(int? roomId = null, int? trainerId = null, int? lessonTypeId = null)
    {
        lock (gate) return sessions.Count(x => (roomId is null || x.RoomId == roomId)
            && (trainerId is null || x.TrainerId == trainerId) && (lessonTypeId is null || x.LessonTypeId == lessonTypeId));
    }

    // Üye ve aylık aidat tutarı
    public IReadOnlyList<Member> GetMembers() { lock (gate) return members.ToArray(); }
    public Member? GetMember(int id) { lock (gate) return members.Find(x => x.Id == id); }
    public Member AddMember(string name, decimal monthlyFee, string? phone, string? email)
    {
        lock (gate) { var member = new Member(nextMemberId++, name, monthlyFee, phone, email); members.Add(member); return member; }
    }
    public void UpdateMember(Member member) { lock (gate) members[IndexOf(members, x => x.Id == member.Id)] = member; }
    public void UpdateMonthlyFee(int id, decimal amount)
    {
        lock (gate) { var index = IndexOf(members, x => x.Id == id); members[index] = members[index] with { MonthlyFee = amount }; }
    }
    public void DeleteMember(int id)
    {
        lock (gate)
        {
            // Ad değil kimlik kullanılır: aynı adlı diğer üye etkilenmez.
            members.RemoveAt(IndexOf(members, x => x.Id == id));
            enrollments.RemoveAll(x => x.MemberId == id);
            bookings.RemoveAll(x => x.MemberId == id);
            // Ödenmiş aidatlar adsız saklanır; geçmiş tahsilat raporu azalmaz.
            archivedPayments.AddRange(dues.Where(x => x.MemberId == id && x.IsPaid)
                .Select(x => new ArchivedPayment(x.Period, x.Amount, x.PaidAt!.Value)));
            dues.RemoveAll(x => x.MemberId == id);
        }
    }

    // Üye ders türü kayıtları
    public IReadOnlyList<Enrollment> GetEnrollments(int memberId)
    {
        lock (gate) return enrollments.Where(x => x.MemberId == memberId).OrderBy(x => x.LessonTypeId).ToArray();
    }
    public IReadOnlyList<int> GetEnrolledMemberIds(int lessonTypeId)
    {
        lock (gate) return enrollments.Where(x => x.LessonTypeId == lessonTypeId).Select(x => x.MemberId).ToArray();
    }
    public void ReplaceEnrollments(int memberId, IReadOnlyList<int> lessonTypeIds)
    {
        lock (gate)
        {
            enrollments.RemoveAll(x => x.MemberId == memberId);
            enrollments.AddRange(lessonTypeIds.Select(id => new Enrollment(memberId, id)));
        }
    }

    // Üye–oturum katılım kayıtları
    public IReadOnlyList<SessionBooking> GetBookingsForMember(int memberId) { lock (gate) return bookings.Where(x => x.MemberId == memberId).ToArray(); }
    public IReadOnlyList<SessionBooking> GetBookingsForSession(int sessionId) { lock (gate) return bookings.Where(x => x.SessionId == sessionId).ToArray(); }
    public void AddBooking(SessionBooking booking) { lock (gate) bookings.Add(booking); }
    public void DeleteBooking(int sessionId, int memberId)
    {
        lock (gate) if (bookings.RemoveAll(x => x.SessionId == sessionId && x.MemberId == memberId) == 0)
            throw new KeyNotFoundException("Katılım kaydı bulunamadı.");
    }

    public void SetAttendance(int sessionId, int memberId, bool? attended)
    {
        lock (gate) bookings[IndexOf(bookings, x => x.SessionId == sessionId && x.MemberId == memberId)] =
            new SessionBooking(sessionId, memberId, attended);
    }
    public IReadOnlyList<SessionBooking> GetBookingsBetween(DateOnly from, DateOnly to)
    {
        lock (gate)
        {
            var ids = ShiftedSessions().Where(x => x.Date >= from && x.Date <= to).Select(x => x.Id).ToHashSet();
            return bookings.Where(x => ids.Contains(x.SessionId)).ToArray();
        }
    }

    // Aylık ödeme kayıtları
    public MembershipDue? GetDue(int memberId, string period)
    {
        lock (gate) return dues.Find(x => x.MemberId == memberId && x.Period == period);
    }
    public void SaveDue(MembershipDue due)
    {
        lock (gate)
        {
            dues.RemoveAll(x => x.MemberId == due.MemberId && x.Period == due.Period);
            dues.Add(due);
        }
    }
    public int AddMissingDues(string period)
    {
        lock (gate)
        {
            var added = members.Where(m => m.MonthlyFee > 0 && !dues.Any(d => d.MemberId == m.Id && d.Period == period))
                .Select(m => new MembershipDue(m.Id, period, m.MonthlyFee, false)).ToArray();
            dues.AddRange(added);
            return added.Length;
        }
    }
    public void DeleteDue(int memberId, string period)
    {
        lock (gate) if (dues.RemoveAll(x => x.MemberId == memberId && x.Period == period) == 0)
            throw new KeyNotFoundException("Aidat kaydı bulunamadı.");
    }
    public IReadOnlyList<DueRecord> GetDues(string? period, int? memberId, bool? isPaid)
    {
        lock (gate) return dues
            .Where(x => (period is null || x.Period == period) && (memberId is null || x.MemberId == memberId)
                && (isPaid is null || x.IsPaid == isPaid))
            .Join(members, d => d.MemberId, m => m.Id, (d, m) => new DueRecord(d.MemberId, m.Name, d.Period, d.Amount, d.IsPaid, d.PaidAt))
            .OrderByDescending(x => x.Period).ThenBy(x => x.MemberName).ThenBy(x => x.MemberId).ToArray();
    }

    // Rapor
    public CollectionTotals GetCollectionTotals(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods)
    {
        lock (gate)
        {
            var paid = Payments().Where(x => x.PaidAt >= from && x.PaidAt <= to).ToArray();
            var pending = dues.Where(x => !x.IsPaid && pendingPeriods.Contains(x.Period)).ToArray();
            var periodPaid = Payments().Where(x => pendingPeriods.Contains(x.Period)).Sum(x => x.Amount);
            return new CollectionTotals(paid.Sum(x => x.Amount), paid.Length, pending.Sum(x => x.Amount), pending.Length, periodPaid);
        }
    }
    public IReadOnlyList<DailyCollection> GetDailyCollections(DateOnly from, DateOnly to)
    {
        lock (gate) return Payments().Where(x => x.PaidAt >= from && x.PaidAt <= to)
            .GroupBy(x => x.PaidAt).Select(g => new DailyCollection(g.Key, g.Sum(x => x.Amount)))
            .OrderBy(x => x.Date).ToArray();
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
