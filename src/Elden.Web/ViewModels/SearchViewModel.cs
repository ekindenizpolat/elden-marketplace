using Elden.Web.Models;

namespace Elden.Web.ViewModels;

public enum ListingSort
{
    EnYeni = 0,
    FiyatArtan = 1,
    FiyatAzalan = 2,
    EnYakin = 3
}

/// <summary>
/// Kategoriye özel filtreler (telefon ve otomobil). Boş bırakılan alan süzmez.
/// Telefon alanları otomobil aramasında, otomobil alanları telefon aramasında yok sayılır.
/// </summary>
public record CategoryFilters(
    /// <summary>Normalleştirilmiş marka anahtarları ("APPLE", "BMW") — iki kategoride de geçerli.</summary>
    IReadOnlyList<string>? Brands = null,
    IReadOnlyList<string>? Models = null,
    IReadOnlyList<string>? BodyTypes = null,
    IReadOnlyList<string>? Colors = null,
    IReadOnlyList<string>? PlateTypes = null,
    IReadOnlyList<int>? StorageGb = null,
    int? MinBatteryPct = null,
    bool Only5g = false,
    int? MinYear = null,
    int? MaxYear = null,
    int? MinKm = null,
    int? MaxKm = null,
    IReadOnlyList<FuelType>? Fuels = null,
    bool PetrolLpg = false,
    IReadOnlyList<TransmissionType>? Transmissions = null,
    bool NoDamageRecord = false,
    bool? HeavyDamageRecord = null,
    IReadOnlyList<int>? RamGb = null,
    IReadOnlyList<decimal>? ScreenInches = null,
    IReadOnlyList<string>? PartTypes = null,
    bool? ComputerWarranty = null,
    /// <summary>Otomobilde seçilen motor/versiyon (örn. 1.0 TCe).</summary>
    IReadOnlyList<string>? CarSeries = null,
    /// <summary>Otomobilde seçilen donanım paketi (örn. Joy).</summary>
    IReadOnlyList<string>? CarTrims = null)
{
    public static readonly CategoryFilters Empty = new();

    public bool IsEmpty =>
        Brands is not { Count: > 0 } && Models is not { Count: > 0 } &&
        BodyTypes is not { Count: > 0 } && Colors is not { Count: > 0 } &&
        PlateTypes is not { Count: > 0 } && StorageGb is not { Count: > 0 } &&
        MinBatteryPct is null && !Only5g &&
        MinYear is null && MaxYear is null && MinKm is null && MaxKm is null &&
        Fuels is not { Count: > 0 } && !PetrolLpg &&
        Transmissions is not { Count: > 0 } && !NoDamageRecord && HeavyDamageRecord is null &&
        RamGb is not { Count: > 0 } && ScreenInches is not { Count: > 0 } &&
        PartTypes is not { Count: > 0 } && ComputerWarranty is null &&
        CarSeries is not { Count: > 0 } && CarTrims is not { Count: > 0 };
}

public record SearchListingsResult(
    IReadOnlyList<ListingCardDto> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public bool HasMore => Page * PageSize < TotalCount;
}

/// <summary>Seçili kategorinin hangi ek filtreleri gösterdiği. Modellenmemiş dallarda <see cref="SearchFacetKind.None"/>.</summary>
public enum SearchFacetKind
{
    None = 0,
    Phone = 1,
    Car = 2,
    Computer = 3
}

/// <param name="Key">Normalleştirilmiş marka anahtarı ("APPLE") — filtre bu değerle çalışır.</param>
public record BrandFacet(string Key, string Name, int Count);
public record ModelFacet(string Name, int Count);
public record BodyTypeFacet(string Name, int Count);
public record ColorFacet(string Name, int Count);
public record PartTypeFacet(string Key, string Label, int Count);

/// <summary>
/// Filtre sütununun kategoriye özel bölümünü besleyen seçenekler. Hepsi mevcut ilanlardan
/// türetilir — elle yazılmış marka listesi yok.
/// </summary>
public record SearchFacets(
    SearchFacetKind Kind,
    IReadOnlyList<BrandFacet> Brands,
    IReadOnlyList<ModelFacet> Models,
    IReadOnlyList<BodyTypeFacet> BodyTypes,
    IReadOnlyList<ColorFacet> Colors,
    IReadOnlyList<int> StorageOptions,
    int? MinYear,
    int? MaxYear,
    IReadOnlyList<int> RamOptions,
    IReadOnlyList<decimal> ScreenOptions,
    IReadOnlyList<PartTypeFacet> PartTypes,
    IReadOnlyList<ModelFacet> CarSeries,
    IReadOnlyList<ModelFacet> CarTrims)
{
    public static readonly SearchFacets Empty = new(SearchFacetKind.None, [], [], [], [], [], null, null, [], [], [], [], []);
}

/// <summary>1b ekranının tüm durumu URL query'sinden gelir; bu model onun birebir karşılığı.</summary>
public class SearchViewModel
{
    public string? Text { get; set; }
    public string? CategorySlug { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public List<ListingCondition> Conditions { get; set; } = [];

    /// <summary>
    /// Seçili konumlar. Birden çok olabilir ve her biri il ya da il+ilçe olabilir:
    /// "İzmir'in tamamı + İstanbul'dan yalnızca Kadıköy" geçerli bir seçimdir.
    /// Boşsa konum süzgeci uygulanmaz.
    /// </summary>
    public List<UserLocation> Locations { get; set; } = [];

    /// <summary>Tek konum seçiliyse o; değilse <c>null</c>. Mesafe ve kayıtlı konum bunu kullanır.</summary>
    public UserLocation? SingleLocation => Locations.Count == 1 ? Locations[0] : null;

    /// <summary>
    /// Kullanıcı adreste açıkça "tüm Türkiye" dedi (<c>?il=tumu</c>). Adreste il olmaması
    /// "kayıtlı konumumu uygula" demek olduğu için bu iki durum ayrı tutulur.
    /// </summary>
    public bool Nationwide { get; set; }

    public double? DistanceKm { get; set; }
    public decimal? MinSellerRating { get; set; }
    public bool IndividualOnly { get; set; }
    public int? RecentDays { get; set; }
    public ListingSort Sort { get; set; } = ListingSort.EnYeni;
    public string View { get; set; } = "izgara";
    public int Page { get; set; } = 1;

    /// <summary>Seçili kategoriye özel filtreler (marka, depolama, model yılı …).</summary>
    public CategoryFilters Category { get; set; } = CategoryFilters.Empty;

    /// <summary>Kategoriye özel bölümün seçenekleri — mevcut ilanlardan türetilir.</summary>
    public SearchFacets Facets { get; set; } = SearchFacets.Empty;

    public SearchListingsResult Results { get; set; } = new([], 0, 1, 24);
    public IReadOnlyList<CategoryOption> Categories { get; set; } = [];

    /// <summary>Seçili dalın üstündeki iz ("Tüm kategoriler › Elektronik"); seçim yoksa boş.</summary>
    public IReadOnlyList<CategoryLink> CategoryTrail { get; set; } = [];

    /// <summary>O an seçili dal — yoksa kullanıcı henüz kök listesindedir.</summary>
    public CategoryLink? CategoryCurrent { get; set; }

    /// <summary>Sütunda listelenen dallar: seçim yoksa kökler, varsa seçili dalın altları.</summary>
    public IReadOnlyList<CategoryLink> CategoryChildren { get; set; } = [];

    /// <summary>Konum süzgecinin okunur hâli ("Kadıköy, İstanbul" · "3 konum" · "Tüm Türkiye").</summary>
    public string LocationLabel => Locations.Count switch
    {
        0 => "Tüm Türkiye",
        1 => Locations[0].Label,
        var count => $"{count} konum"
    };

    /// <summary>Süzgeç sütunundaki il/ilçe seçicilerinin kaynağı.</summary>
    public IReadOnlyList<ProvinceDto> Provinces { get; set; } = [];

    /// <summary>
    /// Mesafe kaydırıcısı yalnızca tek il seçiliyken anlamlı: ölçüm o ilin merkezinden
    /// yapılır. Birden çok konumda tek bir merkez yok, konum yoksa hiç yok.
    /// </summary>
    public bool CanFilterByDistance => SingleLocation is { IsEmpty: false };

    /// <summary>Sonuç başlığının üstündeki kaldırılabilir çipler.</summary>
    public IReadOnlyList<FilterChip> ActiveChips { get; set; } = [];

    public bool HasAnyFilter =>
        MinPrice is not null || MaxPrice is not null || Conditions.Count > 0 ||
        DistanceKm is not null || MinSellerRating is not null || IndividualOnly || RecentDays is not null ||
        Locations.Count > 0 ||
        !string.IsNullOrWhiteSpace(CategorySlug) || !Category.IsEmpty;
}

public record CategoryOption(string Name, string Slug, int Depth);

/// <summary>
/// Filtre sütunundaki kategori gezinmesinin bir adımı.
/// </summary>
/// <param name="Slug">Hedef dal; "Tüm kategoriler" adımında null.</param>
/// <param name="Url">O dala inen /ara adresi — kategoriye özel filtreler düşürülmüş hâliyle.</param>
/// <param name="HasChildren">Altında dal var mı — satırdaki ok bunu gösterir.</param>
public record CategoryLink(string Name, string? Slug, string Url, bool HasChildren = false);

/// <param name="RemoveUrl">Çipin çarpısına basılınca gidilecek adres — o filtre olmadan.</param>
public record FilterChip(string Label, string RemoveUrl);

/// <summary>Üst arama kutusunun yazarken gösterdiği güvenli, küçük sonuç nesnesi.</summary>
public record SearchSuggestionDto(string Label, string Detail, string Url, string Kind);
