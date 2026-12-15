namespace Elden.Web.Models;

/// <summary>Batarya sağlığı — kaynaktaki weak/fair/good/very_good/replaced karşılığı.</summary>
public enum BatteryHealth
{
    Zayif = 0,
    Orta = 1,
    Iyi = 2,
    CokIyi = 3,
    Degistirilmis = 4
}

/// <summary>Garanti kaynağı — none/distributor/importer.</summary>
public enum PhoneWarrantyType
{
    Yok = 0,
    Distributor = 1,
    Ithalatci = 2
}

/// <summary>Telefon kategorisine özel alanlar. Listing ile 1:1 — birincil anahtar ListingId.</summary>
public class PhoneDetail
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public required string Brand { get; set; }
    public required string BrandKey { get; set; }
    public required string Model { get; set; }
    public required string ModelKey { get; set; }
    public required string ModelSlug { get; set; }

    /// <summary>Üretici renk adı: "Beyaz Titanyum", "Ada Çayı" — 58 değerli açık küme.</summary>
    public required string Color { get; set; }

    /// <summary>Depolama (GB). 1 TB = 1024, 2 TB = 2048. Etiket bundan biçimlenir.</summary>
    public int? StorageGb { get; set; }

    public decimal? ScreenInches { get; set; }
    public int? BatteryMah { get; set; }
    public int? FastChargeW { get; set; }
    public decimal? CameraMp { get; set; }

    public bool? Has5g { get; set; }
    public bool? HasWirelessCharging { get; set; }

    /// <summary>4.5G (LTE-A) desteği.</summary>
    public bool? Supports45g { get; set; }

    public PhoneWarrantyType Warranty { get; set; }

    /// <summary>Kaynağın 0–1 arası durum puanı; ilan durumu (Condition) ConditionKey'den gelir.</summary>
    public decimal ConditionScore { get; set; }

    public BatteryHealth? BatteryHealth { get; set; }
    public decimal? BatteryScore { get; set; }

    /// <summary>Batarya sağlığı yüzde aralığı (örn. 85–90).</summary>
    public int? BatteryPctLow { get; set; }

    public int? BatteryPctHigh { get; set; }
}
