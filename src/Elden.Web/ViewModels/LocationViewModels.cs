namespace Elden.Web.ViewModels;

/// <summary>
/// Kullanıcının seçtiği konum. Ana sayfadaki "Yakınında" şeridi ve aramanın il/ilçe
/// süzgeci aynı değeri okur — kullanıcı için tek bir konum vardır (bkz. <c>LocationService</c>).
/// <see cref="City"/> boşsa seçim "tüm Türkiye" demektir.
/// </summary>
public record UserLocation(string? City, string? District)
{
    /// <summary>Süzgeç uygulanmaz: bütün ilanlar.</summary>
    public static readonly UserLocation Everywhere = new(null, null);

    /// <summary>
    /// Adres üzerinde "tüm Türkiye"nin karşılığı (<c>/ara?il=tumu</c>). Boş değer kullanılamaz:
    /// adreste il olmaması "kayıtlı konumumu uygula" demek, bu ise "hiçbir konum uygulama".
    /// </summary>
    public const string NationwideKey = "tumu";

    public bool IsEmpty => string.IsNullOrWhiteSpace(City);

    public bool HasDistrict => !string.IsNullOrWhiteSpace(District);

    /// <summary>"Kadıköy, İstanbul" · "İstanbul" · "Tüm Türkiye".</summary>
    public string Label =>
        IsEmpty ? "Tüm Türkiye"
        : HasDistrict ? $"{District}, {City}"
        : City!;

    /// <summary>Şerit başlığındaki kısa hâli: ilçe varsa ilçe, yoksa il.</summary>
    public string ShortLabel =>
        IsEmpty ? "Tüm Türkiye"
        : HasDistrict ? District!
        : City!;

    /// <summary>Süzgeç listesindeki hâli: ilin tamamı seçiliyse bunu açıkça söyler.</summary>
    public string ChipLabel =>
        IsEmpty ? "Tüm Türkiye"
        : HasDistrict ? $"{City} › {District}"
        : $"{City} (tümü)";

    /// <summary>
    /// Adres karşılığı: <c>İl</c> ya da <c>İl|İlçe</c>. İlçe ile ili birlikte taşımak şart —
    /// "Merkez" düzinelerce ilde var, tek başına bir ilçe adı hangi ile ait olduğunu söylemez.
    /// </summary>
    public string ToQueryValue() => HasDistrict ? $"{City}|{District}" : City ?? "";

    /// <summary>Adresten okur. Tanınmayan biçim <c>null</c> döner; doğrulamayı çağıran yapar.</summary>
    public static UserLocation? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var parts = value.Split('|', 2);
        var city = parts[0].Trim();

        if (string.IsNullOrWhiteSpace(city))
        {
            return null;
        }

        var district = parts.Length > 1 ? parts[1].Trim() : "";

        return new UserLocation(city, string.IsNullOrWhiteSpace(district) ? null : district);
    }
}

/// <param name="ReturnUrl">Seçimden sonra dönülecek sayfa — süzgeçler ve sayfa numarası korunur.</param>
public record LocationPickerViewModel(
    UserLocation Current,
    IReadOnlyList<ProvinceDto> Provinces,
    string ReturnUrl);
