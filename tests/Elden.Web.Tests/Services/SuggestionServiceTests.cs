using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.Services.Erp;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Öneri servisinin modele güvenmediği yerler: fiyat veritabanından gelen aralığa kırpılır,
/// künyede karşılığı olmayan şartlar (takas, kargo) açıklamadan atılır.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class SuggestionServiceTests(DatabaseFixture fixture)
{
    [SkippableTheory]
    // Model aralığın üstünü söylerse tavana, altını söylerse tabana çekilir.
    [InlineData(999_999, true)]
    [InlineData(1, true)]
    [InlineData(0, true)]
    public async Task Fiyat_veritabanindaki_araliga_kirpilir(int modelinDedigi, bool _)
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        await SeedComparablesAsync(seller);

        var model = new FakeLanguageModel($$"""{"fiyat": {{modelinDedigi}}, "gerekce": "deneme"}""");

        await using var db = fixture.CreateContext();
        var result = await CreateService(db, model).SuggestPriceAsync(seller, await DraftIdAsync(seller));

        Assert.True(result.Succeeded);
        var suggestion = result.Value!;

        Assert.InRange(suggestion.Price, suggestion.Low, suggestion.High);
    }

    [SkippableFact]
    public async Task Kunyede_olmayan_sartlar_aciklamadan_atilir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        await SeedComparablesAsync(seller);

        // Yerel model istem kuralına rağmen bunu üretebiliyor — ikinci kapı burada.
        var model = new FakeLanguageModel(
            """{"aciklama": "Telefon çok temiz. Takas seçeneğini de değerlendirebilirim. Kargo bedava."}""");

        await using var db = fixture.CreateContext();
        var result = await CreateService(db, model).SuggestDescriptionAsync(seller, await DraftIdAsync(seller));

        Assert.True(result.Succeeded);

        var description = result.Value!.Description;

        Assert.Contains("Telefon çok temiz", description);
        Assert.DoesNotContain("Takas", description);
        Assert.DoesNotContain("Kargo", description);
    }

    [SkippableFact]
    public async Task Modele_ulasilamazsa_oneri_uretilmez()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        await SeedComparablesAsync(seller);

        var model = new FakeLanguageModel(Result<string>.Failure("Öneri servisine şu an ulaşılamıyor."));

        await using var db = fixture.CreateContext();
        var result = await CreateService(db, model).SuggestDescriptionAsync(seller, await DraftIdAsync(seller));

        Assert.False(result.Succeeded);
    }

    /// <summary>Aralığın hesaplanabilmesi için yeterli benzer ilan + satıcının taslağı.</summary>
    private async Task SeedComparablesAsync(Guid seller)
    {
        await using var db = fixture.CreateContext();

        var categoryId = db.Categories.First(c => c.Slug == CategorySlugs.Phones).Id;

        foreach (var price in new[] { 10_000m, 12_000m, 14_000m, 16_000m, 18_000m, 20_000m })
        {
            db.Listings.Add(Phone(Guid.NewGuid(), categoryId, ListingStatus.Yayinda, price));
        }

        db.Listings.Add(Phone(seller, categoryId, ListingStatus.Taslak, 0));

        await db.SaveChangesAsync();
    }

    private static Listing Phone(Guid seller, Guid categoryId, ListingStatus status, decimal price) =>
        new()
        {
            Title = "iPhone 13 128 GB", Description = "", Slug = "iphone-13",
            City = "İstanbul", District = "Kadıköy",
            SellerId = seller, Status = status, Price = price, CategoryId = categoryId,
            Condition = ListingCondition.AzKullanilmis,
            Phone = new PhoneDetail
            {
                Brand = "Apple", BrandKey = "APPLE",
                Model = "iPhone 13", ModelKey = "IPHONE 13", ModelSlug = "iphone-13",
                Color = "Siyah", StorageGb = 128
            }
        };

    private async Task<Guid> DraftIdAsync(Guid seller)
    {
        await using var db = fixture.CreateContext();

        return db.Listings.First(l => l.SellerId == seller && l.Status == ListingStatus.Taslak).Id;
    }

    private static SuggestionService CreateService(EldenDbContext db, ILanguageModel model)
    {
        var storage = new ImageStorage(Options.Create(new ImageStorageOptions
        {
            RootPath = Path.Combine(Path.GetTempPath(), "elden-test")
        }));

        var cache = new MemoryCache(new MemoryCacheOptions());

        var checkout = TestServices.Checkout(db);

        var drafts = new DraftService(
            db, storage, new FavoriteService(db, storage, TestServices.Notifications(db)),
            new LocationService(db, cache), checkout, cache);

        return new SuggestionService(db, drafts, model);
    }

    /// <summary>Modelin ne döndüğünü testin belirlediği sahte sağlayıcı.</summary>
    private sealed class FakeLanguageModel(Result<string> answer) : ILanguageModel
    {
        public FakeLanguageModel(string json) : this(Result<string>.Success(json)) { }

        public Task<Result<string>> CompleteJsonAsync(
            string systemPrompt, string userPrompt, CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);
    }
}
