namespace Elden.Web.Models;

/// <summary>Bir ilan üzerinden alıcı ile satıcı arasındaki sohbet. (ListingId, BuyerId) benzersizdir.</summary>
public class Conversation : Entity
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public Guid BuyerId { get; set; }
    public Guid SellerId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Sohbet listesi (1h) bu alana göre sıralanır.</summary>
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;

    public bool IsArchivedByBuyer { get; set; }
    public bool IsArchivedBySeller { get; set; }

    public ICollection<Message> Messages { get; set; } = [];
}
