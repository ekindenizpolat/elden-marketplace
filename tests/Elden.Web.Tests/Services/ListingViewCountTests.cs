using Elden.Web.Data;
using Elden.Web.Models;
using Elden.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Görüntülenme sayacının kuralları: kim sayılır, ne sıklıkla sayılır.
/// Sayaç satıcının "kaç kişi baktı" ölçüsü olduğu için üç şey kritik — kendi bakışı
/// sayılmamalı, yenile tuşu sayıyı şişirmemeli, farklı ziyaretçiler ayrı sayılmalı.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class ListingViewCountTests(DatabaseFixture fixture)
{
    [SkippableFact]
    public async Task Ziyaretci_bakinca_sayac_artar()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var listing = await InsertListingAsync(ListingStatus.Yayinda);

        await using var db = fixture.CreateContext();
        var counted = await CreateService(db).RegisterViewAsync(listing.Id, viewerId: null, "1.2.3.4");

        Assert.True(counted);
        Assert.Equal(1, await ViewCountAsync(listing.Id));
    }

    [SkippableFact]
    public async Task Ayni_ziyaretci_pencere_icinde_bir_kez_sayilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var listing = await InsertListingAsync(ListingStatus.Yayinda);

        await using var db = fixture.CreateContext();

        // Tekilleştirme önbellekte tutuluyor: aynı servis örneği üzerinden üç kez bak.
        var service = CreateService(db);

        Assert.True(await service.RegisterViewAsync(listing.Id, null, "1.2.3.4"));
        Assert.False(await service.RegisterViewAsync(listing.Id, null, "1.2.3.4"));
        Assert.False(await service.RegisterViewAsync(listing.Id, null, "1.2.3.4"));

        Assert.Equal(1, await ViewCountAsync(listing.Id));
    }

    [SkippableFact]
    public async Task Farkli_ziyaretciler_ayri_sayilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var listing = await InsertListingAsync(ListingStatus.Yayinda);

        await using var db = fixture.CreateContext();
        var service = CreateService(db);

        Assert.True(await service.RegisterViewAsync(listing.Id, null, "1.2.3.4"));
        Assert.True(await service.RegisterViewAsync(listing.Id, null, "5.6.7.8"));

        Assert.Equal(2, await ViewCountAsync(listing.Id));
    }

    [SkippableFact]
    public async Task Saticinin_kendi_bakisi_sayilmaz()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var listing = await InsertListingAsync(ListingStatus.Yayinda);

        await using var db = fixture.CreateContext();
        var counted = await CreateService(db).RegisterViewAsync(
            listing.Id, listing.SellerId, listing.SellerId.ToString());

        Assert.False(counted);
        Assert.Equal(0, await ViewCountAsync(listing.Id));
    }

    [SkippableFact]
    public async Task Taslak_gorunmedigi_icin_sayilmaz()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var listing = await InsertListingAsync(ListingStatus.Taslak);

        await using var db = fixture.CreateContext();
        var counted = await CreateService(db).RegisterViewAsync(listing.Id, null, "1.2.3.4");

        Assert.False(counted);
        Assert.Equal(0, await ViewCountAsync(listing.Id));
    }

    [SkippableFact]
    public async Task Satilmis_ilanin_trafigi_de_sayilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        // Satılmış ilanın sayfası hâlâ açılabiliyor; satıcının istatistiği o trafiği içerir.
        var listing = await InsertListingAsync(ListingStatus.Satildi);

        await using var db = fixture.CreateContext();

        Assert.True(await CreateService(db).RegisterViewAsync(listing.Id, null, "1.2.3.4"));
        Assert.Equal(1, await ViewCountAsync(listing.Id));
    }

    private async Task<Listing> InsertListingAsync(ListingStatus status)
    {
        var listing = new Listing
        {
            Title = "test ilanı",
            Description = "test",
            Slug = "test-ilani",
            City = "İstanbul",
            District = "Kadıköy",
            SellerId = Guid.NewGuid(),
            Status = status,
            Price = 1000
        };

        await using var db = fixture.CreateContext();
        db.Listings.Add(listing);
        await db.SaveChangesAsync();

        return listing;
    }

    private async Task<int> ViewCountAsync(Guid listingId)
    {
        await using var db = fixture.CreateContext();

        return await db.Listings.Where(l => l.Id == listingId).Select(l => l.ViewCount).SingleAsync();
    }

    private static ListingService CreateService(EldenDbContext db)
    {
        var storage = new ImageStorage(Options.Create(new ImageStorageOptions
        {
            RootPath = Path.Combine(Path.GetTempPath(), "elden-test")
        }));

        // RegisterViewAsync yalnızca bağlam ve önbellek kullanır; AccountService'e dokunmaz.
        return new ListingService(db, accounts: null!, storage, new MemoryCache(new MemoryCacheOptions()));
    }
}
