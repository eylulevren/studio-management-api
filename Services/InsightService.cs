using System.ComponentModel.DataAnnotations;
using System.Globalization;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// [Armanio] Genel Bakış ve Raporlar için türetilmiş bilgiler: gecikmiş aidat, eğitmen hakedişi,
// salon doluluğu, dans stili popülerliği ve yoklama. Yeni tablo gerektirmez; yoklama için
// session_bookings.attended sütunu (database/04_attendance.sql) kullanılır.
public class InsightService(IStudioRepository repository, StudioClock clock)
{
    public async Task<OverdueDuesDto> GetOverdueDuesAsync()
    {
        var today = clock.Today;
        var current = Period(today);
        // "yyyy-MM" metin olarak karşılaştırılabilir: 2026-11 < 2026-12.
        var items = (await repository.GetDuesAsync(null, null, false))
            // 0 TL'lik kayıt borç değildir.
            .Where(x => x.Amount > 0 && string.CompareOrdinal(x.Period, current) < 0)
            .Select(x => new OverdueDueDto(x.MemberId, x.MemberName, x.Period, x.Amount, MonthsBetween(x.Period, today)))
            .OrderByDescending(x => x.MonthsLate).ThenBy(x => x.MemberName).ThenBy(x => x.MemberId)
            .ToArray();
        return new OverdueDuesDto(current, items.Length, items.Select(x => x.MemberId).Distinct().Count(),
            items.Sum(x => x.Amount), items);
    }

    public async Task<TrainerPayoutReportDto> GetTrainerPayoutsAsync(string? period)
    {
        var (name, from, to) = Month(period);
        // Yalnızca bitmiş dersler hakediş doğurur; planlananlar ayrıca sayılır.
        var now = clock.Now;
        var data = await repository.GetPayoutDataAsync(from, to);
        var sessions = data.Sessions;
        var given = sessions.Where(x => x.HasEnded(now)).ToLookup(x => x.TrainerId);
        var history = data.Fees.ToLookup(x => x.TrainerId);
        var rows = data.Trainers.Select(t =>
            {
                // Her ders, yapıldığı gün geçerli olan ücretle hesaplanır; sonraki ücret değişikliği geçmişi etkilemez.
                var fees = given[t.Id].OrderBy(x => x.StartsAt).Select(x => FeeOn(t, history[t.Id], x.Date)).ToArray();
                // Yalnızca art arda aynı olan ücretler birleşir: 700 → 800 → 700 değişiminde son ücret 700 kalır.
                var rates = fees.Length > 0 ? fees.Where((fee, i) => i == 0 || fee != fees[i - 1]).ToArray() : [FeeOn(t, history[t.Id], to)];
                return new TrainerPayoutDto(t.Id, t.Name, rates[^1], fees.Length, fees.Sum(), rates);
            })
            .OrderByDescending(x => x.Amount).ThenBy(x => x.Trainer).ToArray();
        return new TrainerPayoutReportDto(name, from, to, rows.Sum(x => x.Amount), rows,
            sessions.Count(x => !x.HasEnded(now)));
    }

    // O gün geçerli ücret: en son başlayan kayıt. Kayıtlardan önceki günler için ilk bilinen ücret kullanılır.
    private static decimal FeeOn(Trainer trainer, IEnumerable<TrainerFee> history, DateOnly day)
    {
        var fees = history.OrderBy(x => x.EffectiveFrom).ToArray();
        return (fees.LastOrDefault(x => x.EffectiveFrom <= day) ?? fees.FirstOrDefault())?.HourlyFee ?? trainer.HourlyFee;
    }

    public async Task<OccupancyReportDto> GetOccupancyAsync(string? period)
    {
        var (name, from, to) = Month(period);
        var data = await repository.GetOccupancyDataAsync(from, to);
        var (sessions, bookings) = (data.Sessions, data.Bookings);
        var perSession = bookings.GroupBy(x => x.SessionId).ToDictionary(g => g.Key, g => g.Count());
        UsageRowDto Row(int id, string rowName, IReadOnlyCollection<Session> items)
        {
            var booked = items.Sum(s => perSession.GetValueOrDefault(s.Id));
            return new UsageRowDto(id, rowName, items.Count, booked,
                sessions.Count == 0 ? 0 : (int)Math.Round(items.Count * 100m / sessions.Count),
                items.Count == 0 ? 0 : Math.Round((decimal)booked / items.Count, 1));
        }
        var rooms = data.Rooms
            .Select(r => Row(r.Id, r.Name, sessions.Where(s => s.RoomId == r.Id).ToArray()))
            .OrderByDescending(x => x.SessionCount).ThenBy(x => x.Name).ToArray();
        var lessons = data.LessonTypes
            .Select(l => Row(l.Id, l.Name, sessions.Where(s => s.LessonTypeId == l.Id).ToArray()))
            .OrderByDescending(x => x.BookingCount).ThenByDescending(x => x.SessionCount).ThenBy(x => x.Name).ToArray();
        return new OccupancyReportDto(name, from, to, sessions.Count, bookings.Count,
            bookings.Count(x => x.Attended == true), bookings.Count(x => x.Attended is not null), rooms, lessons);
    }

    public async Task<AttendanceDto> GetAttendanceAsync(int sessionId)
    {
        var session = await repository.GetSessionAsync(sessionId) ?? throw new KeyNotFoundException("Oturum bulunamadı.");
        var byName = StringComparer.Create(new CultureInfo("tr-TR"), true);
        var names = (await repository.GetMembersAsync()).ToDictionary(x => x.Id, x => x.Name);
        var rows = (await repository.GetBookingsForSessionAsync(sessionId))
            .Where(x => names.ContainsKey(x.MemberId))
            .Select(x => new AttendanceRowDto(x.MemberId, names[x.MemberId], x.Attended))
            .OrderBy(x => x.MemberName, byName).ToArray();
        var booked = rows.Select(x => x.MemberId).ToHashSet();
        var candidates = (await repository.GetEnrolledMemberIdsAsync(session.LessonTypeId))
            .Where(id => !booked.Contains(id) && names.ContainsKey(id))
            .Select(id => new LookupDto(id, names[id])).OrderBy(x => x.Name, byName).ThenBy(x => x.Id).ToArray();
        return new AttendanceDto(sessionId, rows, candidates);
    }

    public async Task<AttendanceDto> SetAttendanceAsync(int sessionId, int memberId, AttendanceRequest request)
    {
        var session = await repository.GetSessionAsync(sessionId) ?? throw new KeyNotFoundException("Oturum bulunamadı.");
        if (!(await repository.GetBookingsForSessionAsync(sessionId)).Any(x => x.MemberId == memberId))
            throw new KeyNotFoundException("Üye bu oturuma kayıtlı değil.");
        // Henüz başlamamış derse (bugün akşamki ders dahil) "geldi" yazılamaz.
        if (request.Attended == true && !session.HasStarted(clock.Now))
            throw new ValidationException("Ders başlamadan 'geldi' işaretlenemez.");
        await repository.SetAttendanceAsync(sessionId, memberId, request.Attended);
        return await GetAttendanceAsync(sessionId);
    }

    private (string Name, DateOnly From, DateOnly To) Month(string? period)
    {
        var name = string.IsNullOrWhiteSpace(period) ? Period(clock.Today) : period.Trim();
        if (!DateOnly.TryParseExact(name + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            throw new ValidationException("Dönem yyyy-MM biçiminde olmalıdır; örnek: 2026-12.");
        InputRules.Date(from);
        return (name, from, from.AddMonths(1).AddDays(-1));
    }

    private static string Period(DateOnly day) => day.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static int MonthsBetween(string period, DateOnly today)
    {
        var year = int.Parse(period[..4], CultureInfo.InvariantCulture);
        var month = int.Parse(period[5..7], CultureInfo.InvariantCulture);
        return (today.Year - year) * 12 + today.Month - month;
    }
}
