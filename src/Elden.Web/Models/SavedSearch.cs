namespace Elden.Web.Models;

/// <summary>Kayıtlı arama. NotifyOnNew ise Hangfire işi yeni eşleşmeleri kullanıcıya bildirir.</summary>
public class SavedSearch : Entity
{
    public Guid UserId { get; set; }

    public required string Name { get; set; }
    public string? Query { get; set; }

    /// <summary>Filtrelerin serileştirilmiş hâli (jsonb): kategori, fiyat aralığı, km, durum.</summary>
    public string FiltersJson { get; set; } = "{}";

    public bool NotifyOnNew { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastNotifiedAt { get; set; }
}
