using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;

namespace StudioManagement.Services;

// Farklı servislerin aynı para, ad ve dönem doğrulama kurallarını kullanmasını sağlar.
public static class InputRules
{
    public static decimal Money(decimal? value, string field)
    {
        // Geçersiz tutar yuvarlanıp kaydedilmez; iki basamağı aşarsa istek reddedilir.
        if (value is null || value < 0 || value > 1000000 || decimal.Round(value.Value, 2) != value)
            throw new ValidationException($"{field} 0-1000000 arasında, en fazla iki ondalık basamaklı olmalıdır.");
        return value.Value;
    }

    // [Armanio] Boş veya yalnızca boşluktan oluşan ad, arayüz atlatılsa bile API'de reddedilir.
    public static string Name(string? value, string field)
    {
        // Görünmez karakterler (sıfır genişlikli boşluk, yön işareti vb.) atılır; kalan ad en az bir harf veya rakam içermelidir.
        var trimmed = new string((value ?? "").Where(c => !IsInvisible(c)).ToArray()).Trim();
        if (trimmed.Length < 2 || trimmed.Length > 100)
            throw new ValidationException($"{field} boş olamaz; 2-100 karakter olmalıdır.");
        if (!trimmed.Any(char.IsLetterOrDigit))
            throw new ValidationException($"{field} en az bir harf veya rakam içermelidir.");
        return trimmed;
    }

    // Son dört karakter Unicode'da harf veya simge sayılır ama ekranda boş görünür.
    private static bool IsInvisible(char c) =>
        char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        || c is '\u115F' or '\u1160' or '\u3164' or '\uFFA0' or '\u2800';

    // [Armanio] Telefon: rakam, boşluk, parantez, tire ve başta + olabilir;
    // yurt içi numara 0 ile başlayan 11 rakam, + ile başlayan uluslararası numara 10-13 rakam içermelidir.
    public static string? Phone(string? value)
    {
        var trimmed = (value ?? "").Trim();
        if (trimmed.Length == 0) return null;
        var digits = trimmed.Count(char.IsAsciiDigit);
        var valid = trimmed.StartsWith('+')
            ? digits is >= 10 and <= 13
            : digits == 11 && trimmed.FirstOrDefault(char.IsAsciiDigit) == '0';
        if (trimmed.Length > 25 || !valid || !Regex.IsMatch(trimmed, @"^\+?[0-9 ()-]+$"))
            throw new ValidationException("Telefon 0 ile başlayan 11 rakam olmalıdır; örnek: 0532 000 00 00.");
        return trimmed;
    }

    public static string? Email(string? value)
    {
        var trimmed = (value ?? "").Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length > 254 || !Regex.IsMatch(trimmed, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            throw new ValidationException("Geçerli bir e-posta adresi girin; örnek: ad@ornek.com.");
        return trimmed;
    }

    // [Armanio] Takvim ve rapor tarihleri makul bir aralıkta olmalıdır; 9999 gibi uç yıllar hesapta taşma yapar.
    public static DateOnly Date(DateOnly value)
    {
        if (value.Year is < 2000 or > 2100) throw new ValidationException("Tarih 2000 ile 2100 yılları arasında olmalıdır.");
        return value;
    }

    // [Armanio] Dönem yyyy-MM biçiminde olmalı; örnek 2026-12.
    public static string Period(string? period)
    {
        if (period is null || period.Length != 7 || !DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) || first.Year < 2000)
            throw new ValidationException("Dönem yyyy-MM biçiminde olmalıdır; örnek: 2026-12.");
        return period;
    }

    // [Armanio] Ad karşılaştırması büyük/küçük harf ve baştaki/sondaki boşluktan bağımsızdır.
    // Türkçe kuralı sabittir (I-ı, İ-i); sonuç API'nin çalıştığı bilgisayarın diline göre değişmez.
    private static readonly CompareInfo turkish = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
    public static bool SameName(string a, string b) =>
        turkish.Compare(a.Trim(), b.Trim(), CompareOptions.IgnoreCase) == 0;
}
