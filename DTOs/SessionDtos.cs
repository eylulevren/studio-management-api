using System.ComponentModel.DataAnnotations;

namespace StudioManagement.DTOs;

// Oturum ekleme veya güncelleme isteğini ve programa gönderilen yanıtları tanımlar.
public record TodaySessionDto(
    int Id,
    string Time,
    string Lesson,
    string Room,
    string Trainer);

public record SessionDto(
    int Id,
    DateOnly Date,
    string Time,
    int LessonTypeId,
    string Lesson,
    int RoomId,
    string Room,
    int TrainerId,
    string Trainer);

public class SessionRequest
{
    [Required(ErrorMessage = "Tarih zorunludur (yyyy-MM-dd).")]
    public DateOnly? Date { get; set; }

    [Required(ErrorMessage = "Saat zorunludur (HH.mm).")]
    [RegularExpression(@"^([01]\d|2[0-3])\.[0-5]\d$", ErrorMessage = "Saat HH.mm biçiminde olmalıdır; örnek: 17.00.")]
    public string Time { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir ders türü kimliği girin.")]
    public int LessonTypeId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir salon kimliği girin.")]
    public int RoomId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir eğitmen kimliği girin.")]
    public int TrainerId { get; set; }
}

// [Armanio] Haftalık takvim yanıtı: haftanın Pazartesi ve Pazar günü ile o haftanın oturumları.
public record WeeklySessionsDto(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<SessionDto> Sessions);

// [Armanio] Haftayı kopyalama: from haftasındaki oturumlar to haftasının aynı gün ve saatine eklenir.
public class CopyWeekRequest
{
    [Required(ErrorMessage = "Kaynak hafta zorunludur (yyyy-MM-dd).")]
    public DateOnly? From { get; set; }

    [Required(ErrorMessage = "Hedef hafta zorunludur (yyyy-MM-dd).")]
    public DateOnly? To { get; set; }

    public bool IncludeMembers { get; set; }
}

public record SkippedSessionDto(DateOnly Date, string Time, string Lesson, string Room, string Reason);

public record CopyWeekDto(
    int CreatedCount,
    int MemberCount,
    int SkippedMemberCount,
    IReadOnlyList<SkippedSessionDto> Skipped);

// [Armanio] Bekleme listesi. Enabled false ise veritabanında 07 SQL'i çalıştırılmamıştır.
// Full: salonun kontenjanı dolu; yalnızca dolu ve başlamamış derse sıraya üye yazılır.
public record WaitlistDto(int SessionId, bool Enabled, bool Full, int? Capacity, int BookedCount,
    IReadOnlyList<WaitlistRowDto> Members, IReadOnlyList<LookupDto> Candidates);
public record WaitlistRowDto(int Position, int MemberId, string MemberName);
public class WaitlistRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir üye seçin.")]
    public int MemberId { get; set; }
}
