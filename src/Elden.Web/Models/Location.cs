namespace Elden.Web.Models;

/// <summary>
/// İl — resmî liste (81 kayıt). Kimlik uygulama tarafından üretilmez: plaka kodu
/// doğal anahtardır (Adana 1, İstanbul 34), o yüzden bu iki tablo <see cref="Entity"/>
/// türevi değil ve Guid taşımaz.
///
/// Kaynak: <c>data/locations/provinces.json</c> (TurkiyeAPI, MIT).
/// </summary>
public class Province
{
    /// <summary>Plaka kodu.</summary>
    public int Id { get; set; }

    public required string Name { get; set; }

    /// <summary>Adres yolları ve karşılaştırma için: "afyonkarahisar", "k-maras" değil.</summary>
    public required string Slug { get; set; }

    /// <summary>Büyükşehirde merkez ilçe yoktur; eski "Merkez" birden çok ilçeye bölünmüştür.</summary>
    public bool IsMetropolitan { get; set; }

    /// <summary>İl merkezinin konumu — "x km çevresi" filtresi için başlangıç noktası.</summary>
    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public ICollection<District> Districts { get; set; } = [];
}

/// <summary>İlçe — resmî liste (973 kayıt). Kimlik kaynaktaki ilçe kodudur.</summary>
public class District
{
    public int Id { get; set; }

    public int ProvinceId { get; set; }
    public Province? Province { get; set; }

    public required string Name { get; set; }

    public required string Slug { get; set; }
}
