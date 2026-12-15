using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>1i'deki favori kartı: karta ek olarak fiyat değişimi ve satış durumu bilgisi taşır.</summary>
public record FavoriteCardDto(
    ListingCardDto Card,
    /// <summary>Karşılaştırma tabanı: son fiyat değişikliğinden önceki fiyat.</summary>
    decimal PriceBaseline,
    /// <summary>
    /// Bir önceki fiyata göre yüzde değişim: eksi düştü, artı arttı. Rozet ve üstü çizili
    /// eski fiyat bundan çizilir. Değişim yoksa — ya da küçük ve görülmüşse — null.
    /// </summary>
    int? PriceChangePercent,
    /// <summary>Fiyat değişti ve kullanıcı bu değişimi henüz görmedi; kart vurgulanır.</summary>
    bool IsPriceChangeNew,
    ListingStatus Status,
    string RootCategorySlug,
    string RootCategoryName)
{
    public bool IsSold => Status == ListingStatus.Satildi;

    /// <summary>"Fiyatı düşenler" süzgeci ve başlıktaki sayı buna bakar.</summary>
    public bool Dropped => PriceChangePercent < 0;
}

/// <summary>Üstteki çipler: kök kategori başına bir çip + "Fiyatı düşenler".</summary>
public record FavoriteChip(string Label, string Value, int Count);

public record FavoritesResult(
    IReadOnlyList<FavoriteCardDto> Items,
    int TotalCount,
    int DroppedCount,
    IReadOnlyList<FavoriteChip> Categories,
    string? Filter);
