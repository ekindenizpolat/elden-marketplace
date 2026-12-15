using Elden.Web.Data;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Aktarılan arşiv merkez ilçeleri il adıyla yazıyor ("Erzincan/Erzincan"); düzeltilmezse
/// bu ilanlar ilçe süzgecinden düşer. Kurallar burada sabitlenir.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class LocationSeederTests(DatabaseFixture fixture)
{
    [SkippableFact]
    public async Task Resmi_liste_eksiksiz_ekilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await using var db = fixture.CreateContext();
        await SeedLocationsAsync(db);

        Assert.Equal(81, await db.Provinces.CountAsync());
        Assert.Equal(973, await db.Districts.CountAsync());

        // Plaka kodu doğal anahtar: Adana 1, İstanbul 34.
        Assert.Equal("Adana", (await db.Provinces.FindAsync(1))!.Name);
        Assert.Equal("İstanbul", (await db.Provinces.FindAsync(34))!.Name);
    }

    [SkippableTheory]
    // Merkez ilçesi bölünmemiş il: il adı "Merkez"e çevrilir.
    [InlineData("Erzincan", "Erzincan", "Merkez")]
    [InlineData("Afyonkarahisar", "Afyon", "Merkez")]
    // Tek halefi olan büyükşehir merkezi.
    [InlineData("Trabzon", "Trabzon", "Ortahisar")]
    [InlineData("Muğla", "Muğla", "Menteşe")]
    // Ad değişiklikleri ve yazım.
    [InlineData("Ankara", "Kazan", "Kahramankazan")]
    [InlineData("İstanbul", "Eyüp", "Eyüpsultan")]
    [InlineData("Zonguldak", "Karadenizereğli", "Ereğli")]
    // Merkezi birden çok ilçeye bölünmüş büyükşehir: hangisi olduğu bilinemez, boşaltılır.
    [InlineData("Van", "Van", "")]
    [InlineData("Malatya", "Malatya", "")]
    // Zaten resmî olan değer olduğu gibi kalır.
    [InlineData("İstanbul", "Kadıköy", "Kadıköy")]
    public async Task Konum_metni_resmi_yazima_cekilir(string il, string ilce, string beklenen)
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await using var db = fixture.CreateContext();
        await SeedLocationsAsync(db);

        var listing = await AddListingAsync(db, il, ilce);

        await LocationSeeder.NormalizeListingsAsync(db);

        await using var fresh = fixture.CreateContext();
        var saved = await fresh.Listings.FindAsync(listing.Id);

        Assert.Equal(beklenen, saved!.District);
        Assert.Equal(il, saved.City);
    }

    [SkippableFact]
    public async Task Duzeltme_tekrar_calistirilabilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await using var db = fixture.CreateContext();
        await SeedLocationsAsync(db);
        await AddListingAsync(db, "Erzincan", "Erzincan");

        var first = await LocationSeeder.NormalizeListingsAsync(db);
        var second = await LocationSeeder.NormalizeListingsAsync(db);

        Assert.Equal(1, first.Rewritten);
        // İkinci turda dokunacak satır kalmaz.
        Assert.Equal(0, second.Rewritten);
        Assert.Equal(0, second.Cleared);
    }

    private static async Task SeedLocationsAsync(EldenDbContext db)
    {
        if (await db.Provinces.AnyAsync())
        {
            return;
        }

        await LocationSeeder.SeedAsync(db, DataDirectory());
    }

    /// <summary>Depodaki `data/` klasörü — testler gerçek veri dosyalarını okur.</summary>
    private static string DataDirectory()
    {
        // "data" değil "data/locations" aranır: derleme çıktısında da bir data klasörü
        // var (araç kataloğu oraya kopyalanıyor) ve arama orada durup depodaki gerçek
        // klasöre hiç ulaşamıyordu.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
               && !Directory.Exists(Path.Combine(directory.FullName, "data", "locations")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new DirectoryNotFoundException("data/locations klasörü bulunamadı.")
            : Path.Combine(directory.FullName, "data");
    }

    private static async Task<Listing> AddListingAsync(EldenDbContext db, string city, string district)
    {
        var listing = new Listing
        {
            Title = "test", Description = "test", Slug = "test",
            City = city, District = district,
            SellerId = Guid.NewGuid(),
            Status = ListingStatus.Yayinda,
            Price = 100
        };

        db.Listings.Add(listing);
        await db.SaveChangesAsync();

        return listing;
    }
}
