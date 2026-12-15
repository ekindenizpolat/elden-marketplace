namespace Elden.Web.Helpers;

/// <summary>
/// TCKN (11 hane, bireysel) ve VKN (10 hane, kurumsal) doğrulaması. Fatura için yasal
/// zorunluluk: ERP'ye giden <c>TCVKN</c> alanı bunlardan biri olmak zorunda.
///
/// Uzunluk kontrolü yetmez — kullanıcı 11 rakam yazdı diye numara geçerli olmaz. İkisinin
/// de resmî sağlama (checksum) kuralı var; yanlış numara faturayı GİB'de reddettirir,
/// hatayı da satış anında değil gün sonunda görürsün.
/// </summary>
public static class TurkishIdentity
{
    /// <summary>Rakam dışındaki her şeyi atar (boşluk, tire).</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = new string(value.Where(char.IsDigit).ToArray());

        return digits.Length == 0 ? null : digits;
    }

    /// <summary>TCKN ya da VKN olarak geçerli mi? Uzunluğa göre kural seçilir.</summary>
    public static bool IsValid(string? value) => Normalize(value) switch
    {
        { Length: 11 } tckn => IsValidTckn(tckn),
        { Length: 10 } vkn => IsValidVkn(vkn),
        _ => false
    };

    /// <summary>
    /// TCKN sağlaması: ilk hane 0 olamaz; 1-9. hanelerin tek ve çift sıralı toplamlarından
    /// 10. hane, ilk 10 hanenin toplamının mod 10'undan 11. hane üretilir.
    /// </summary>
    public static bool IsValidTckn(string value)
    {
        if (value.Length != 11 || value[0] == '0' || !value.All(char.IsDigit))
        {
            return false;
        }

        var digits = value.Select(c => c - '0').ToArray();

        var oddSum = digits[0] + digits[2] + digits[4] + digits[6] + digits[8];
        var evenSum = digits[1] + digits[3] + digits[5] + digits[7];

        var tenth = ((oddSum * 7) - evenSum) % 10;

        if (tenth < 0)
        {
            tenth += 10;
        }

        if (tenth != digits[9])
        {
            return false;
        }

        var eleventh = digits.Take(10).Sum() % 10;

        return eleventh == digits[10];
    }

    /// <summary>
    /// VKN sağlaması (Maliye algoritması): her hanenin sırasına göre türetilen değerler
    /// toplanır, 10'a tümleyeni son haneyi verir.
    /// </summary>
    public static bool IsValidVkn(string value)
    {
        if (value.Length != 10 || !value.All(char.IsDigit))
        {
            return false;
        }

        var digits = value.Select(c => c - '0').ToArray();
        var sum = 0;

        for (var index = 0; index < 9; index++)
        {
            var temporary = (digits[index] + 9 - index) % 10;

            if (temporary == 9)
            {
                sum += temporary;
                continue;
            }

            // 2^(9-index) mod 9 — büyük sayı üretmeden aynı sonucu verir.
            sum += (temporary * (int)Math.Pow(2, 9 - index)) % 9;
        }

        var check = (10 - (sum % 10)) % 10;

        return check == digits[9];
    }

    /// <summary>Ekranda gösterilecek hâli: son dört hane açık, gerisi maskeli.</summary>
    public static string Mask(string? value)
    {
        var digits = Normalize(value);

        return digits is null || digits.Length < 4
            ? "—"
            : new string('*', digits.Length - 4) + digits[^4..];
    }
}
