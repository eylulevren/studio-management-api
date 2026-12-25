using System.Security.Cryptography;
using System.Text;

namespace StudioManagement.Services;

// [Armanio] Tek yönetici şifresiyle giriş. Şifre "Auth:Password" ayarından (user-secrets veya ortam değişkeni) okunur;
// ayar boşsa giriş istenmez. Oturum anahtarı süreç içinde üretilir: API yeniden başlayınca tekrar giriş yapılır.
public class AuthService(IConfiguration configuration, TimeProvider time)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(1);
    private const int MaxFailures = 5;

    private readonly string password = configuration["Auth:Password"] ?? "";
    private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
    private readonly object gate = new();
    private int failures;
    private DateTimeOffset lockedUntil;

    public bool Enabled => password.Length > 0;

    // Yanlış şifrede null döner. Art arda 5 yanlış denemeden sonra 1 dakika deneme kabul edilmez.
    public string? Login(string attempt, out bool locked)
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            locked = now < lockedUntil;
            if (locked) return null;
            // Özetler sabit sürede karşılaştırılır; yanıt süresi şifre hakkında bilgi vermez.
            if (!CryptographicOperations.FixedTimeEquals(Hash(attempt), Hash(password)))
            {
                if (++failures >= MaxFailures) (failures, lockedUntil) = (0, now + LockTime);
                return null;
            }
            failures = 0;
            var expires = (now + Lifetime).ToUnixTimeSeconds().ToString();
            return $"{expires}.{Sign(expires)}";
        }
    }

    public bool IsValid(string token)
    {
        var parts = token.Split('.');
        return parts.Length == 2
            && long.TryParse(parts[0], out var expires)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[1]), Encoding.UTF8.GetBytes(Sign(parts[0])))
            && time.GetUtcNow().ToUnixTimeSeconds() < expires;
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
    private string Sign(string value) => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value)));
}
