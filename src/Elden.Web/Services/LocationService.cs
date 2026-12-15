using System.Globalization;
using Elden.Web.Data;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Elden.Web.Services;

/// <summary>
/// Resmî il/ilçe listesi ve kullanıcının seçili konumu.
///
/// Konum tek bir değerdir: ana sayfadaki "Yakınında" şeridi, aramanın il/ilçe süzgeci ve
/// nav'daki seçici hep bunu okur/yazar. Oturum açmış kullanıcıda profildeki adres de
/// güncellenir, böylece başka bir cihazda da aynı konumla karşılaşır.
///
/// Liste ayda bir değişir ama her sayfa yükünde okunur — bellekte tutulur (bkz.
/// <see cref="Data.LocationSeeder"/>).
/// </summary>
public class LocationService(EldenDbContext db, IMemoryCache cache)
{
    private const string ProvincesCacheKey = "locations";
    private const string CentresCacheKey = "location-centres";

    private static readonly TimeSpan CatalogLifetime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// İl/ilçe listesi — resmî başvuru tablosundan (81 il, 973 ilçe). Eskiden mevcut
    /// ilanlardan türetiliyordu, o yüzden yalnızca ilan görülmüş ilçeler seçilebiliyordu.
    /// </summary>
    public async Task<IReadOnlyList<ProvinceDto>> GetProvincesAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(ProvincesCacheKey, out IReadOnlyList<ProvinceDto>? cached) && cached is not null)
        {
            return cached;
        }

        var pairs = await db.Districts
            .AsNoTracking()
            .Select(d => new { City = d.Province!.Name, District = d.Name })
            .ToListAsync(cancellationToken);

        // Sıralama Türkçe harmanlamayla veritabanında değil, burada yapılır.
        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: false);

        var provinces = pairs
            .GroupBy(p => p.City)
            .OrderBy(g => g.Key, comparer)
            .Select(g => new ProvinceDto(
                g.Key,
                g.Select(p => p.District).OrderBy(d => d, comparer).ToList()))
            .ToList();

        return cache.Set<IReadOnlyList<ProvinceDto>>(ProvincesCacheKey, provinces, CatalogLifetime);
    }

    /// <summary>
    /// İl/ilçe çifti resmî listede var mı? İkisi de boşsa (henüz seçilmediyse) geçerli sayılır —
    /// zorunluluk yayınlarken denetlenir. İlçesi boş, ili dolu ilanlar da kabul edilir:
    /// merkezi bölünmüş büyükşehirlerdeki arşiv ilanları öyle duruyor.
    /// </summary>
    public async Task<bool> IsKnownAsync(string city, string district, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(city))
        {
            return string.IsNullOrWhiteSpace(district);
        }

        if (string.IsNullOrWhiteSpace(district))
        {
            return await db.Provinces.AnyAsync(p => p.Name == city, cancellationToken);
        }

        return await db.Districts
            .AnyAsync(d => d.Name == district && d.Province!.Name == city, cancellationToken);
    }

    /// <summary>
    /// Gelen seçimi resmî listeye oturtur. Tanınmayan il "tüm Türkiye"ye düşer; ili tanınıp
    /// ilçesi tanınmayan seçim ilçesiz kabul edilir — kullanıcı il düzeyinde sonuç görsün,
    /// boş sayfa değil. <see cref="UserLocation.NationwideKey"/> gelirse seçim bilinçli olarak boştur.
    /// </summary>
    public async Task<UserLocation> NormalizeAsync(
        string? city, string? district, CancellationToken cancellationToken = default)
    {
        city = city?.Trim();
        district = district?.Trim();

        if (string.IsNullOrWhiteSpace(city) || city == UserLocation.NationwideKey)
        {
            return UserLocation.Everywhere;
        }

        if (!await db.Provinces.AnyAsync(p => p.Name == city, cancellationToken))
        {
            return UserLocation.Everywhere;
        }

        if (string.IsNullOrWhiteSpace(district))
        {
            return new UserLocation(city, null);
        }

        var known = await db.Districts
            .AnyAsync(d => d.Name == district && d.Province!.Name == city, cancellationToken);

        return new UserLocation(city, known ? district : null);
    }

    /// <summary>
    /// Etkin konum. Sıra bilinçli: çerez <b>geçici</b> seçimdir (nav'daki seçici, arama
    /// süzgeci) ve o an ne yapıldığını söyler, önce o gelir; yoksa oturum açmış kullanıcının
    /// profilindeki <b>kalıcı</b> adrese düşülür — yeni cihazda da konumu hazır olsun.
    ///
    /// Geçici seçim tarayıcı kapanınca biter, kullanıcı kendi şehrine döner.
    /// </summary>
    public async Task<UserLocation> ResolveAsync(
        Guid? userId, UserLocation? fromCookie, CancellationToken cancellationToken = default)
    {
        if (fromCookie is not null)
        {
            return fromCookie;
        }

        if (userId is not { } id)
        {
            return UserLocation.Everywhere;
        }

        var saved = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.City, u.District })
            .FirstOrDefaultAsync(cancellationToken);

        return saved is null || string.IsNullOrWhiteSpace(saved.City)
            ? UserLocation.Everywhere
            : new UserLocation(saved.City, saved.District);
    }

    /// <summary>
    /// Seçili ilin merkez koordinatı — mesafe süzgecinin ve "bana en yakın" sıralamasının
    /// dayanağı. İlçe koordinatı şemada yok, bu yüzden ölçüm hep il merkezinden yapılır.
    /// Konum seçilmemişse <c>null</c>: sabit bir merkezden ölçmek yanlış sonuç verirdi.
    /// </summary>
    public async Task<(double Latitude, double Longitude)?> GetCentreAsync(
        UserLocation location, CancellationToken cancellationToken = default)
    {
        if (location.IsEmpty)
        {
            return null;
        }

        var centres = await GetCentresAsync(cancellationToken);

        return centres.TryGetValue(location.City!, out var centre) ? centre : null;
    }

    private async Task<IReadOnlyDictionary<string, (double Latitude, double Longitude)>> GetCentresAsync(
        CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CentresCacheKey, out IReadOnlyDictionary<string, (double, double)>? cached)
            && cached is not null)
        {
            return cached;
        }

        var rows = await db.Provinces
            .AsNoTracking()
            .Select(p => new { p.Name, p.Latitude, p.Longitude })
            .ToListAsync(cancellationToken);

        var centres = rows.ToDictionary(r => r.Name, r => (r.Latitude, r.Longitude));

        return cache.Set<IReadOnlyDictionary<string, (double, double)>>(
            CentresCacheKey, centres, CatalogLifetime);
    }
}
