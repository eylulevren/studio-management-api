using System.ComponentModel.DataAnnotations;

namespace StudioManagement.DTOs;

// [Armanio] Gecikmiş aidatlar: dönemi bu aydan önce olan ve hâlâ ödenmemiş aidatlar.
public record OverdueDuesDto(
    string CurrentPeriod,
    int Count,
    int MemberCount,
    decimal Total,
    IReadOnlyList<OverdueDueDto> Items);

public record OverdueDueDto(int MemberId, string MemberName, string Period, decimal Amount, int MonthsLate);

// [Armanio] Eğitmen hakedişi: bitmiş her oturum 1 saat sayılır ve o gün geçerli ücretle çarpılır.
// PlannedCount: dönemde olup henüz bitmemiş, hakedişe katılmayan oturumlar.
public record TrainerPayoutReportDto(
    string Period,
    DateOnly From,
    DateOnly To,
    decimal Total,
    IReadOnlyList<TrainerPayoutDto> Trainers,
    int PlannedCount);

// HourlyFees: dönemde ücret değiştiyse birden çok değer içerir; HourlyFee bunların sonuncusudur.
public record TrainerPayoutDto(int TrainerId, string Trainer, decimal HourlyFee, int SessionCount, decimal Amount,
    IReadOnlyList<decimal> HourlyFees);

// [Armanio] Salon doluluğu ve dans stili popülerliği (bir ay için).
public record OccupancyReportDto(
    string Period,
    DateOnly From,
    DateOnly To,
    int SessionCount,
    int BookingCount,
    int AttendedCount,
    int MarkedCount,
    IReadOnlyList<UsageRowDto> Rooms,
    IReadOnlyList<UsageRowDto> LessonTypes);

// Share: bu satırın oturum payı (0–100). AverageAttendees: oturum başına kayıtlı üye.
public record UsageRowDto(int Id, string Name, int SessionCount, int BookingCount, int Share, decimal AverageAttendees);

// [Armanio] Yoklama listesi: oturuma kayıtlı üyeler ve geldi/gelmedi durumu.
// Candidates: dersin türüne kayıtlı olup bu oturuma henüz eklenmemiş üyeler.
public record AttendanceDto(int SessionId, IReadOnlyList<AttendanceRowDto> Members, IReadOnlyList<LookupDto> Candidates);
public record AttendanceRowDto(int MemberId, string MemberName, bool? Attended);

public class AttendanceRequest
{
    // null: yoklama temizlenir; true: geldi; false: gelmedi.
    public bool? Attended { get; set; }
}
