using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>İlanlarım panelinin (1j) bir satırı.</summary>
public record MyListingRowDto(
    Guid Id,
    string Slug,
    string Title,
    string? CoverUrl,
    decimal Price,
    int ViewCount,
    int MessageCount,
    ListingStatus Status,
    DateTime CreatedAt,
    DateTime? PublishedAt,
    DateTime? BumpedAt,
    DateTime? SoldAt,
    /// <summary>
    /// Satın alınmış öne çıkarma hizmetinin bitişi. Geçmişse ya da boşsa hizmet yok.
    /// Satıcı ne aldığını ve ne zamana kadar sürdüğünü kendi listesinde görmeli.
    /// </summary>
    DateTime? FeaturedUntil = null,
    /// <summary>
    /// Yönetim ilanı kaldırdıysa gerekçesi. Satıcı sebebi görmeden ne düzelteceğini bilemez.
    /// </summary>
    string? ModerationNote = null);

public record MyListingsResult(
    IReadOnlyList<MyListingRowDto> Rows,
    IReadOnlyDictionary<ListingStatus, int> Counts,
    /// <summary>Başlık satırındaki özet: satıcının tüm ilanlarının toplamı.</summary>
    int TotalViews,
    int TotalMessages,
    ListingStatus Tab);
