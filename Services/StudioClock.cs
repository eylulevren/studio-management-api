namespace StudioManagement.Services;

// Sunucunun konumu değişse bile “bugün” hesabı İstanbul saatine göre yapılır.
public class StudioClock
{
    private readonly TimeZoneInfo timeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    // [Armanio] Dersin başlayıp başlamadığı saatle birlikte karşılaştırılır.
    public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, timeZone);
    public DateOnly Today => DateOnly.FromDateTime(Now);
}
