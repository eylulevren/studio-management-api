using System.ComponentModel.DataAnnotations;

namespace StudioManagement.DTOs;

// Üye, ders kaydı ve aidat işlemlerinde kullanılan JSON alanlarını tanımlar.
public record MemberDto(int Id, string Name, decimal MonthlyFee, string? Phone = null, string? Email = null);

public record MemberLessonsDto(
    int MemberId,
    IReadOnlyList<LookupDto> Lessons);

public record MonthlyFeeDto(
    int MemberId,
    decimal MonthlyFee,
    string Currency);

public record MembershipDueDto(
    int MemberId,
    string Period,
    decimal Amount,
    bool IsPaid,
    bool IsRecorded,
    string Currency,
    DateOnly? PaidAt = null);

public class MemberRequest
{
    [Required(ErrorMessage = "Üye adı zorunludur.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Üye adı 2-100 karakter olmalıdır.")]
    public string Name { get; set; } = "";

    // [Armanio] İsteğe bağlı aylık aidat. Yeni üyede boşsa 0, düzenlemede boşsa mevcut tutar korunur.
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Aidat 0 ile 1000000 arasında olmalıdır.")]
    public decimal? MonthlyFee { get; set; }

    // [Armanio] İsteğe bağlı. Alan gönderilmezse mevcut değer korunur, boş metin gönderilirse silinir.
    public string? Phone { get; set; }
    public string? Email { get; set; }
}

// Boş dizi tüm ders seçimlerini kaldırır; alanı hiç göndermemek geçersizdir.
public class MemberLessonsRequest
{
    [Required(ErrorMessage = "Ders kimlikleri zorunludur; kaydı kaldırmak için boş dizi gönderin.")]
    public int[]? LessonTypeIds { get; set; }
}

public class MonthlyFeeRequest
{
    [Required(ErrorMessage = "Aylık aidat zorunludur.")]
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Aidat 0 ile 1000000 arasında olmalıdır.")]
    public decimal? MonthlyFee { get; set; }
}

public class MembershipDueRequest
{
    [Required(ErrorMessage = "Dönem tutarı zorunludur.")]
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Tutar 0 ile 1000000 arasında olmalıdır.")]
    public decimal? Amount { get; set; }
    [Required(ErrorMessage = "Ödeme durumu (isPaid) zorunludur.")]
    public bool? IsPaid { get; set; }

    // [Armanio] İsteğe bağlı ödeme günü (yyyy-MM-dd). Ödendi ve boşsa önceki gün korunur, yoksa bugün yazılır.
    public DateOnly? PaidAt { get; set; }
}

// [Armanio] Aidat listesi satırı; paidAt ödeme yapılan gündür (yoksa null).
public record DueListItemDto(
    int MemberId,
    string MemberName,
    string Period,
    decimal Amount,
    bool IsPaid,
    DateOnly? PaidAt,
    string Currency);

// [Armanio] Seçilen dönemde aidat kaydı olmayan üye ve önerilen aylık tutarı.
public record MemberWithoutDueDto(int MemberId, string MemberName, decimal MonthlyFee);

// [Armanio] Bir dönemin eksik aidatlarını toplu açar: {"period":"2026-12"}
public class CreateMissingDuesRequest
{
    [Required(ErrorMessage = "Dönem zorunludur (yyyy-MM).")]
    public string Period { get; set; } = "";
}

public record CreateMissingDuesDto(string Period, int CreatedCount);

// [Armanio] Yeni aidat kaydı: {"memberId":1,"period":"2026-12","amount":1800,"isPaid":false}
public class CreateDueRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir üye seçin.")]
    public int MemberId { get; set; }

    [Required(ErrorMessage = "Dönem zorunludur (yyyy-MM).")]
    public string Period { get; set; } = "";

    // Boşsa üyenin aylık aidatı kullanılır.
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Tutar 0 ile 1000000 arasında olmalıdır.")]
    public decimal? Amount { get; set; }

    [Required(ErrorMessage = "Ödeme durumu (isPaid) zorunludur.")]
    public bool? IsPaid { get; set; }

    // İsteğe bağlı: geçmiş bir ödemeyi girerken ödeme günü. Boşsa bugün yazılır.
    public DateOnly? PaidAt { get; set; }
}

// [Armanio] Üyenin katıldığı bir oturum (Ders Kayıtları ekranı).
public record MemberSessionDto(
    int SessionId,
    DateOnly Date,
    string Time,
    string Lesson,
    string Room,
    string Trainer);

// [Armanio] Üyeyi oturuma ekleme gövdesi: {"sessionId":3}
public class MemberSessionRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir oturum seçin.")]
    public int SessionId { get; set; }
}
