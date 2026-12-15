namespace Elden.Web.Models;

/// <summary>Fiyat değişim kaydı — "%12 düştü" rozeti ve fiyat düşüşü bildirimleri bundan beslenir.</summary>
public class PriceHistory : Entity
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public decimal Price { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}
