namespace Elden.Web.Models;

/// <summary>
/// Dışarıdan aktarılan ilanların künyesi. Gerçek kullanıcı kaydı olmayan alanlar
/// (satıcı puanı, favori sayısı) domain'i kirletmesin diye burada durur.
/// (Source, ExternalId) benzersizdir — içe aktarma tekrar çalıştırılabilir.
/// </summary>
public class ListingImport
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>Kaynak adı: "letgo".</summary>
    public required string Source { get; set; }

    public required string ExternalId { get; set; }
    public required string ExternalUrl { get; set; }

    /// <summary>Kaynaktaki satıcı tipi: "regular", "pro".</summary>
    public string? SellerType { get; set; }

    public decimal? SellerRating { get; set; }
    public bool IsPlusSeller { get; set; }

    public int FavoriteCount { get; set; }

    /// <summary>Kaynaktaki fotoğraf sayısı — gerçek görsel yok, .ph-img placeholder sayısı.</summary>
    public int ImageCount { get; set; }

    public bool HasVideo { get; set; }

    public DateTime ImportedAt { get; set; } = DateTime.UtcNow;
}
