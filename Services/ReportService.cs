using System.ComponentModel.DataAnnotations;
using System.Globalization;
using StudioManagement.DTOs;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// [Armanio] Haftalık ve aylık tahsilat raporu.
// Tahsilat: ödeme günü (paidAt) aralığa düşen ödenmiş aidatların toplamı.
// Bekleyen: aralığın kapsadığı aylara ait, henüz ödenmemiş aidatların toplamı.
// Toplamlar repository'de (PostgreSQL'de SUM/COUNT ile) hesaplanır; tüm kayıtlar API'ye taşınmaz.
public class ReportService(IStudioRepository repository, StudioClock clock)
{
    public async Task<CollectionReportDto> GetCollectionReportAsync(string? type, DateOnly? date)
    {
        var day = InputRules.Date(date ?? clock.Today);
        var (from, to) = type switch
        {
            "weekly" => (day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), day.AddDays(-(((int)day.DayOfWeek + 6) % 7) + 6)),
            "monthly" or null or "" => (new DateOnly(day.Year, day.Month, 1), new DateOnly(day.Year, day.Month, 1).AddMonths(1).AddDays(-1)),
            _ => throw new ValidationException("type yalnızca weekly veya monthly olabilir.")
        };
        // Bekleyen aidat ve tahsilat oranı, rapor gününün ait olduğu tek aya göre hesaplanır.
        // (Ay sonuna denk gelen haftada iki ayın bütün bekleyenleri sayılmaz.)
        var periods = new[] { day.ToString("yyyy-MM", CultureInfo.InvariantCulture) };
        var data = await repository.GetCollectionDataAsync(from, to, periods);
        var totals = data.Totals;
        var daily = data.Daily.ToDictionary(x => x.Date, x => x.Amount);
        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
            .Select(i => from.AddDays(i))
            .Select(d => new DailyCollectionDto(d, daily.GetValueOrDefault(d)))
            .ToArray();
        return new CollectionReportDto(type == "weekly" ? "weekly" : "monthly", from, to,
            totals.Collected, totals.PaidCount, totals.Pending, totals.PendingCount, "TRY", days,
            periods[0], totals.PeriodPaid);
    }
}
