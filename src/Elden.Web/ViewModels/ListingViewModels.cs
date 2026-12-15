using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>Arama sonuçlarındaki kart (1b). Kartta gösterilmeyen alan taşınmaz.</summary>
public record ListingCardDto(
    Guid Id,
    string Slug,
    string Title,
    decimal Price,
    string City,
    string District,
    ListingCondition? Condition,
    DateTime CreatedAt,
    int ImageCount,
    double? DistanceKm,
    /// <summary>Gerçek kapak görseli; içe aktarılan ilanlarda yok, yer tutucu çizilir.</summary>
    string? CoverUrl = null,
    /// <summary>Satın alınmış öne çıkarma hizmeti sürüyor — kartta rozet çıkar.</summary>
    bool IsFeatured = false);

/// <summary>İlan detayı (1d). Kategoriye özel alanlar <see cref="Specs"/> içinde hazır metin olarak gelir.</summary>
public record ListingDetailDto(
    Guid Id,
    string Slug,
    string Title,
    string Description,
    decimal Price,
    bool IsNegotiable,
    ListingCondition? Condition,
    DeliveryOption Delivery,
    string City,
    string District,
    DateTime CreatedAt,
    int ViewCount,
    int ImageCount,
    IReadOnlyList<ListingImageDto> Photos,
    IReadOnlyList<CategoryCrumb> Breadcrumb,
    IReadOnlyList<ListingSpec> Specs,
    SellerCardDto Seller,
    IReadOnlyList<ListingCardDto> Similar,
    CarPanelDiagramViewModel? CarPanels,
    /// <summary>Satılmış ilan da açılır — bağlantısı elinde olan (favori, sohbet) durumu görsün.</summary>
    ListingStatus Status,
    /// <summary>
    /// Kategorinin kendi detay tablosu var mı (otomobil, telefon)? Varsa künye galerinin
    /// yanında satır satır listelenir; yoksa ilan altındaki dört sütunlu ızgarada durur.
    /// Modellenmemiş kategorilerde künye birkaç satırdan ibaret, panel boş görünürdü.
    /// </summary>
    bool HasSpecPanel = false)
{
    public bool IsSold => Status == ListingStatus.Satildi;
}

public record CategoryCrumb(string Name, string Slug);

public record ListingImageDto(string ThumbUrl, string DetailUrl);

/// <summary>1d'deki dört sütunlu künye ızgarasının bir hücresi.</summary>
public record ListingSpec(string Label, string Value);

public record SellerCardDto(
    Guid Id,
    string DisplayName,
    string Initials,
    string? AvatarUrl,
    DateTime MemberSince,
    decimal? Rating,
    int ReviewCount,
    int ActiveListingCount);

/// <summary>Ana sayfadaki kategori bağlantısı ve yayındaki ilan sayısı.</summary>
public record HomeCategoryTile(string Name, string Slug, int ListingCount);

public record HomePageDto(
    IReadOnlyList<HomeCategoryTile> Categories,
    IReadOnlyList<HomeCategoryTile> PopularCategories,
    /// <summary>"Yakınında" şeridi — seçili il/ilçedeki en yeni ilanlar; konum yoksa boş.</summary>
    IReadOnlyList<ListingCardDto> Nearby,
    IReadOnlyList<ListingCardDto> Newest,
    /// <summary>Şeridin başlığında ve seçim çağrısında gösterilen konum.</summary>
    UserLocation Location);
