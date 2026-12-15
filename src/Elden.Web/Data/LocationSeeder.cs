using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Data;

/// <summary>
/// Resmî il/ilçe listesini <c>data/locations/*.json</c> dosyalarından eker
/// (TurkiyeAPI v2, MIT — 81 il, 973 ilçe). Kimliğe göre çalışır, tekrar çalıştırılabilir.
///
/// Ayrıca aktarılan arşiv ilanlarının konum metinlerini resmî yazıma hizalar; bkz.
/// <see cref="NormalizeListingsAsync"/>.
/// </summary>
public static class LocationSeeder
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task SeedAsync(
        EldenDbContext db, string dataDirectory, CancellationToken cancellationToken = default)
    {
        var provinces = await ReadAsync<ProvinceRow>(dataDirectory, "provinces.json", cancellationToken);
        var districts = await ReadAsync<DistrictRow>(dataDirectory, "districts.json", cancellationToken);

        var existingProvinces = await db.Provinces.ToDictionaryAsync(p => p.Id, cancellationToken);
        var existingDistricts = await db.Districts.ToDictionaryAsync(d => d.Id, cancellationToken);

        foreach (var row in provinces)
        {
            if (!existingProvinces.TryGetValue(row.Id, out var province))
            {
                province = new Province { Id = row.Id, Name = row.Name, Slug = row.Slug };
                db.Provinces.Add(province);
            }

            province.Name = row.Name;
            province.Slug = row.Slug;
            province.IsMetropolitan = row.IsMetropolitan;
            province.Latitude = row.Coordinates?.Latitude ?? 0;
            province.Longitude = row.Coordinates?.Longitude ?? 0;
        }

        foreach (var row in districts)
        {
            if (!existingDistricts.TryGetValue(row.Id, out var district))
            {
                district = new District
                {
                    Id = row.Id, ProvinceId = row.ProvinceId, Name = row.Name, Slug = row.Slug
                };

                db.Districts.Add(district);
            }

            district.ProvinceId = row.ProvinceId;
            district.Name = row.Name;
            district.Slug = row.Slug;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Aktarılan ilanların il/ilçe metinlerini resmî listeye taşır. Kaynak veri merkez
    /// ilçeleri il adıyla yazmış ("Erzincan/Erzincan") ve birkaç ilçede eski adı kullanmış;
    /// düzeltilmezse bu ilanlar ilçe süzgecinden düşer.
    ///
    /// Merkezi birden çok ilçeye bölünmüş büyükşehirlerde (Van, Malatya, Denizli, Şanlıurfa)
    /// hangi ilçe olduğu veriden bilinemez: ilçe boşaltılır. İl bilgisi durduğu için ilan
    /// il süzgecinde görünmeye devam eder — bilinmeyen bir ilçe uydurmaktansa boş bırakılır.
    ///
    /// Yalnızca resmî listeyle eşleşmeyen satırlara dokunur; tekrar çalıştırılabilir.
    /// </summary>
    public static async Task<LocationFixReport> NormalizeListingsAsync(
        EldenDbContext db, CancellationToken cancellationToken = default)
    {
        var provinces = await db.Provinces.AsNoTracking().ToListAsync(cancellationToken);
        var districts = await db.Districts.AsNoTracking().ToListAsync(cancellationToken);

        if (provinces.Count == 0)
        {
            throw new InvalidOperationException("Önce il/ilçe listesi ekilmeli (SeedAsync).");
        }

        var provinceNames = provinces.ToDictionary(p => Key(p.Name), p => p);
        var official = districts
            .GroupBy(d => d.ProvinceId)
            .ToDictionary(g => g.Key, g => g.Select(d => d.Name).ToHashSet(KeyComparer));

        var report = new LocationFixReport();

        var listings = await db.Listings
            .Where(l => l.City != "" && l.District != "")
            .Select(l => new { l.Id, l.City, l.District })
            .ToListAsync(cancellationToken);

        foreach (var listing in listings)
        {
            if (!provinceNames.TryGetValue(Key(listing.City), out var province))
            {
                report.UnknownProvince++;
                continue;
            }

            var known = official.GetValueOrDefault(province.Id) ?? [];

            if (known.Contains(listing.District))
            {
                continue;
            }

            // Merkez ilçe il adıyla yazılmış ya da eski adıyla kalmış.
            var replacement = Replacement(listing.City, listing.District, province, known);

            await db.Listings
                .Where(l => l.Id == listing.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.District, replacement), cancellationToken);

            if (replacement.Length == 0)
            {
                report.Cleared++;
            }
            else
            {
                report.Rewritten++;
            }
        }

        return report;
    }

    /// <summary>
    /// Eski ad → resmî ad. Merkez ilçesi bölünmemişse "Merkez", tek halefi varsa o ilçe,
    /// birden çok halefi varsa boş (hangisi olduğu bilinemez).
    /// </summary>
    private static string Replacement(
        string city, string district, Province province, IReadOnlySet<string> known)
    {
        // Tek halefi olan büyükşehir merkezleri — ilçe sınırı eski merkezle aynı.
        var singleSuccessor = province.Name switch
        {
            "Trabzon" => "Ortahisar",
            "Aydın" => "Efeler",
            "Tekirdağ" => "Süleymanpaşa",
            "Muğla" => "Menteşe",
            _ => null
        };

        // Kaynakta gördüğümüz eski/yanlış yazımlar.
        var renamed = (province.Name, district) switch
        {
            ("Ankara", "Kazan") => "Kahramankazan",
            ("İstanbul", "Eyüp") => "Eyüpsultan",
            ("Malatya", "Arapkir") => "Arapgir",
            ("Samsun", "Ondokuzmayıs") => "19 Mayıs",
            ("Zonguldak", "Karadenizereğli") => "Ereğli",
            _ => null
        };

        if (renamed is not null && known.Contains(renamed))
        {
            return renamed;
        }

        // "Erzincan/Erzincan" ya da "Afyonkarahisar/Afyon" gibi merkez yazımları.
        var isCentral = KeyComparer.Equals(city, district)
                        || KeyComparer.Equals(district, "Merkez")
                        || (province.Name == "Afyonkarahisar" && KeyComparer.Equals(district, "Afyon"));

        if (!isCentral)
        {
            return district;
        }

        if (known.Contains("Merkez"))
        {
            return "Merkez";
        }

        return singleSuccessor is not null && known.Contains(singleSuccessor) ? singleSuccessor : "";
    }

    private static async Task<List<T>> ReadAsync<T>(
        string dataDirectory, string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataDirectory, "locations", fileName);

        await using var stream = File.OpenRead(path);

        return await JsonSerializer.DeserializeAsync<List<T>>(stream, Json, cancellationToken)
               ?? throw new InvalidOperationException($"{fileName} okunamadı.");
    }

    /// <summary>Türkçe büyük/küçük harf ("İzmir" = "izmir") duyarsız karşılaştırma.</summary>
    private static string Key(string value) => value.Trim().ToUpper(Turkish);

    private static readonly IEqualityComparer<string> KeyComparer =
        StringComparer.Create(Turkish, ignoreCase: true);

    private record ProvinceRow(
        int Id, string Name, string Slug, bool IsMetropolitan, CoordinatesRow? Coordinates);

    private record CoordinatesRow(double Latitude, double Longitude);

    private record DistrictRow(
        int Id, string Name, string Slug, [property: JsonPropertyName("provinceId")] int ProvinceId);
}

/// <summary>Konum düzeltmesinin özeti — araç çıktısında raporlanır.</summary>
public class LocationFixReport
{
    /// <summary>Resmî ada çevrilen ilan sayısı ("Erzincan" → "Merkez").</summary>
    public int Rewritten { get; set; }

    /// <summary>İlçesi boşaltılan ilan sayısı (merkezi bölünmüş büyükşehirler).</summary>
    public int Cleared { get; set; }

    /// <summary>İli listede bulunamayan ilan sayısı — beklenen değer sıfır.</summary>
    public int UnknownProvince { get; set; }
}
