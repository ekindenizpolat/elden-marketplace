namespace Elden.Web.Models;

/// <summary>
/// Bilgisayar ilanına özel alanlar. İlanın masaüstü, dizüstü veya bileşen olduğu
/// <see cref="Listing.Category"/> üzerinden belirlenir; ortak teknik alanlar burada tutulur.
/// </summary>
public class ComputerDetail
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public required string Brand { get; set; }
    public required string BrandKey { get; set; }

    public int? RamGb { get; set; }
    public decimal? ScreenInches { get; set; }

    /// <summary>Bileşen türünün kaynak anahtarı (gpu, ram, motherboard gibi).</summary>
    public string? PartType { get; set; }

    /// <summary>Bileşen türünün kullanıcıya gösterilen Türkçe adı.</summary>
    public string? PartTypeLabel { get; set; }

    public string? Connection { get; set; }
    public int? CapacityGb { get; set; }
    public bool? HasWarranty { get; set; }

    /// <summary>Kaynağın 0–1 aralığındaki ürün durumu puanı.</summary>
    public decimal ConditionScore { get; set; }
}
