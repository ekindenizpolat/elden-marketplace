namespace Elden.Web.Models;

/// <summary>Satıcı değerlendirmesi (1–5). Satıcı profilindeki (1g) puan ortalaması bundan gelir.</summary>
public class Review : Entity
{
    public Guid SellerId { get; set; }
    public Guid AuthorId { get; set; }

    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>1–5 arası yıldız.</summary>
    public int Rating { get; set; }

    public string? Body { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
