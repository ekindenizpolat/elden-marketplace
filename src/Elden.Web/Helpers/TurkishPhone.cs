namespace Elden.Web.Helpers;

/// <summary>
/// TR cep telefonu normalleştirme. Kayıt formunda (2b) ülke kodu ayrı bir kutuda (+90)
/// duruyor; kullanıcı "0532 111 22 33", "532 111 22 33" veya "+90 532 111 22 33" yazabilir.
/// </summary>
public static class TurkishPhone
{
    private const string CountryCode = "+90";

    /// <summary>Rakamlara indirger ve +905321112233 biçimine getirir. Geçersizse null.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = new string(value.Where(char.IsDigit).ToArray());

        // Ülke kodu ve baştaki sıfır kırpılır: 90 5xx… / 0 5xx… / 5xx…
        if (digits.Length == 12 && digits.StartsWith("90", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        // TR cep numaraları 10 hane ve 5 ile başlar.
        if (digits.Length != 10 || digits[0] != '5')
        {
            return null;
        }

        return CountryCode + digits;
    }

    public static bool IsValid(string? value) => Normalize(value) is not null;

    /// <summary>Ekranda gösterim: +90 532 111 22 33.</summary>
    public static string Format(string normalized) =>
        normalized.Length == 13
            ? $"{normalized[..3]} {normalized[3..6]} {normalized[6..9]} {normalized[9..11]} {normalized[11..]}"
            : normalized;

    /// <summary>Kod ekranında numarayı maskeli göster: +90 5xx xxx 42 18.</summary>
    public static string Mask(string normalized) =>
        normalized.Length == 13
            ? $"{normalized[..3]} 5xx xxx {normalized[9..11]} {normalized[11..]}"
            : normalized;
}
