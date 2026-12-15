namespace Elden.Web.Models;

public enum FuelType
{
    Benzin = 0,
    Dizel = 1,
    Elektrik = 2,
    Hibrit = 3
}

public enum TransmissionType
{
    Manuel = 0,
    Otomatik = 1
}

public enum DrivetrainType
{
    OndenCekis = 0,
    ArkadanItis = 1,
    DortCeker = 2,
    Diger = 3
}

public enum PlateType
{
    TrPlaka = 0,
    MaPlaka = 1,
    YabanciPlaka = 2
}

public enum CarPanelCondition
{
    Original = 0,
    LocallyPainted = 1,
    Painted = 2,
    Replaced = 3
}

/// <summary>
/// Otomobil kategorisine özel alanlar. Listing ile 1:1 — birincil anahtar ListingId.
/// Kategoriye özel her alan burada; genel <see cref="ListingAttribute"/> torbası
/// yalnızca henüz modellenmemiş kategoriler için.
/// </summary>
public class CarDetail
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public required string Brand { get; set; }

    /// <summary>Filtrelerde kullanılan normalleştirilmiş marka anahtarı: "ALFA ROMEO".</summary>
    public required string BrandKey { get; set; }

    public required string Model { get; set; }

    /// <summary>Marka ile model arasındaki katalog seviyesi: ör. "Civic", "Egea".</summary>
    public string? Series { get; set; }

    /// <summary>Donanım paketi: "RIO 1.5 EX DSL HB ADVANCE". Kaynakta üçte bir oranında boş.</summary>
    public string? Trim { get; set; }

    public int ModelYear { get; set; }
    public int Km { get; set; }

    public FuelType Fuel { get; set; }
    public TransmissionType Transmission { get; set; }
    public DrivetrainType Drivetrain { get; set; }
    public PlateType Plate { get; set; }

    /// <summary>"Hatchback 5 Kapı", "Sedan", "SUV" — 18 değerli açık küme, enum değil.</summary>
    public required string BodyType { get; set; }

    public required string Color { get; set; }

    public bool HasLpg { get; set; }
    public bool HasDamageRecord { get; set; }
    public bool HasHeavyDamageRecord { get; set; }
    public bool HasLien { get; set; }
    public bool HasWarranty { get; set; }
    public bool AcceptsTradeIn { get; set; }

    /// <summary>Kaynağın 0–1 arası durum puanı; ilan durumu (Condition) bundan türetilir.</summary>
    public decimal ConditionScore { get; set; }

    /// <summary>Ekspertiz parça sayısı (kaynakta daima 13).</summary>
    public int PanelsDeclared { get; set; }

    public int PanelsOriginal { get; set; }
    public int PanelsPainted { get; set; }
    public int PanelsLocallyPainted { get; set; }
    public int PanelsReplaced { get; set; }

    /// <summary>Parça anahtarı → ekspertiz durumu. İlan formunda 13 parça ayrı ayrı seçilir.</summary>
    public string? PanelConditionsJson { get; set; }
}
