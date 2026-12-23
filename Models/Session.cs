namespace StudioManagement.Models;

// Belirli bir tarih ve saatte hangi dersin, hangi salonda, hangi eğitmenle yapılacağını tutar.
public record Session(
    int Id,
    DateOnly Date,
    TimeOnly Time,
    int LessonTypeId,
    int RoomId,
    int TrainerId
)
{
    // [Armanio] Her ders 1 saat sayılır; çakışma kontrolü ve hakediş aynı süreyi kullanır.
    public static readonly TimeSpan Duration = TimeSpan.FromHours(1);
    public DateTime StartsAt => Date.ToDateTime(Time);
    public bool HasStarted(DateTime now) => StartsAt <= now;
    public bool HasEnded(DateTime now) => now - StartsAt >= Duration;
    // 10.00 dersi 10.15 ile çakışır, 11.00 ile çakışmaz. Gece yarısını aşan dersler de doğru karşılaştırılır.
    public bool Overlaps(Session other) => (StartsAt - other.StartsAt).Duration() < Duration;
}
