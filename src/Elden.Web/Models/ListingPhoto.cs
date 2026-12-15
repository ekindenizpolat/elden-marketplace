namespace Elden.Web.Models;

/// <summary>İlan fotoğrafı. Depoda thumb/card/detail/orijinal türevleri aynı anahtardan üretilir.</summary>
public class ListingPhoto : Entity
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>Nesne deposundaki anahtar (uzantısız), örn. "listings/2026/08/ab12cd".</summary>
    public required string StorageKey { get; set; }

    /// <summary>Sürükle-bırak sıralaması; 0 = kapak.</summary>
    public int Order { get; set; }

    public int Width { get; set; }
    public int Height { get; set; }
    public string? BlurHash { get; set; }
    public string? AltText { get; set; }
}
