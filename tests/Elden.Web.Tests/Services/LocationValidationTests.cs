using Elden.Web.Data;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.Services.Erp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// İl/ilçe ilanda metin olarak saklanıyor; tek koruma kayıt yolundaki doğrulama.
/// Resmî listeye uymayan değer kabul edilmemeli — yoksa katalog yeniden kirlenir.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class LocationValidationTests(DatabaseFixture fixture)
{
    [SkippableTheory]
    [InlineData("İstanbul", "Kadıköy", true)]
    [InlineData("Erzincan", "Merkez", true)]
    // İl doğru, ilçe uydurma.
    [InlineData("İstanbul", "Bilinmeyen", false)]
    // İlçe başka ilin.
    [InlineData("İstanbul", "Ortahisar", false)]
    // İl uydurma.
    [InlineData("Atlantis", "Merkez", false)]
    // Arşiv ilanlarında ilçe boş kalabiliyor (merkezi bölünmüş büyükşehirler).
    [InlineData("Van", "", true)]
    // Henüz seçilmemiş: ara kayıt eksik veriyi kabul eder.
    [InlineData("", "", true)]
    public async Task Konum_resmi_listeye_gore_dogrulanir(string il, string ilce, bool beklenen)
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await EnsureLocationsAsync();

        var seller = Guid.NewGuid();

        await using var db = fixture.CreateContext();
        var service = CreateService(db);

        await service.GetOrCreateDraftAsync(seller);

        var result = await service.SavePricingAsync(
            seller, price: 1000, isNegotiable: false, delivery: DeliveryOption.Elden, city: il, district: ilce);

        Assert.Equal(beklenen, result.Succeeded);
    }

    private async Task EnsureLocationsAsync()
    {
        await using var db = fixture.CreateContext();

        if (!await db.Provinces.AnyAsync())
        {
            await LocationSeeder.SeedAsync(db, DataDirectory());
        }
    }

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

    private static DraftService CreateService(EldenDbContext db)
    {
        var storage = new ImageStorage(Options.Create(new ImageStorageOptions
        {
            RootPath = Path.Combine(Path.GetTempPath(), "elden-test")
        }));

        var cache = new MemoryCache(new MemoryCacheOptions());

        var checkout = TestServices.Checkout(db);

        return new DraftService(
            db, storage, new FavoriteService(db, storage, TestServices.Notifications(db)),
            new LocationService(db, cache), checkout, cache);
    }
}
