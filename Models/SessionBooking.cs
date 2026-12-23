namespace StudioManagement.Models;

// [Armanio] Üyeyi belirli bir oturuma (tarih + saat + salon) bağlar.
// Enrollment ders türüne kayıttır; SessionBooking tek bir derse katılım kaydıdır.
// [Armanio] Attended: null = yoklama alınmadı, true = geldi, false = gelmedi.
public record SessionBooking(
    int SessionId,
    int MemberId,
    bool? Attended = null);
