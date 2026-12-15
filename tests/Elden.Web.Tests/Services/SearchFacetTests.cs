using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Filtre sütununun marka → model davranışı. Telefonda model listesi hiç yoktu: marka
/// seçilince otomobildeki gibi o markanın modelleri çıkmalı, seçilmeden hiç çıkmamalı.
///
/// Markalar uydurma ("Testfon"): aynı koleksiyondaki başka testler de Apple/Samsung
/// telefonu ekliyor, sayı doğrulamaları onlara takılmasın.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class SearchFacetTests(DatabaseFixture fixture)
{
    private const string Brand = "Testfon";
    private const string BrandKey = "TESTFON";
    private const string OtherBrand = "Denemefon";

    [Fact]
    public void Bilgisayar_kendi_filtresini_kullanir()
    {
        Assert.Equal(SearchFacetKind.Computer, SearchService.FacetKindOf(CategorySlugs.Computers));
        Assert.Equal(SearchFacetKind.Computer, SearchService.FacetKindOf(CategorySlugs.DesktopComputers));
        Assert.Equal(SearchFacetKind.Computer, SearchService.FacetKindOf(CategorySlugs.LaptopComputers));
        Assert.Equal(SearchFacetKind.Computer, SearchService.FacetKindOf(CategorySlugs.ComputerComponents));
        Assert.Equal(SearchFacetKind.None, SearchService.FacetKindOf(CategorySlugs.Electronics));
        Assert.Equal(SearchFacetKind.Phone, SearchService.FacetKindOf(CategorySlugs.Phones));
    }

    [SkippableFact]
    public async Task Masaustu_marka_filtresi_sonuclari_daraltir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        const string firstBrand = "Testmasa";
        const string firstKey = "TESTMASA";
        const string secondBrand = "Başkamasa";

        await using (var seed = fixture.CreateContext())
        {
            var categoryId = await seed.Categories
                .Where(c => c.Slug == CategorySlugs.DesktopComputers)
                .Select(c => (Guid?)c.Id)
                .SingleAsync();

            seed.Listings.AddRange(
                Computer(categoryId, firstBrand, 16, 23.8m, hasWarranty: true),
                Computer(categoryId, firstBrand, 16, 23.8m, hasWarranty: true),
                Computer(categoryId, secondBrand, 32, 27m, hasWarranty: false));
            await seed.SaveChangesAsync();
        }

        await using var db = fixture.CreateContext();
        var search = new SearchService(db, Storage());
        var facets = await search.GetFacetsAsync(CategorySlugs.DesktopComputers);

        Assert.Equal(SearchFacetKind.Computer, facets.Kind);
        Assert.Contains(facets.Brands, brand => brand.Key == firstKey && brand.Count == 2);
        Assert.Contains(16, facets.RamOptions);
        Assert.Contains(32, facets.RamOptions);
        Assert.Contains(23.8m, facets.ScreenOptions);
        Assert.Contains(27m, facets.ScreenOptions);

        var results = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.DesktopComputers,
            Category = new CategoryFilters(Brands: [firstKey])
        }, null, null);

        Assert.Equal(2, results.TotalCount);
        Assert.All(results.Items, item => Assert.Contains(firstBrand, item.Title));

        var ramResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.DesktopComputers,
            Category = new CategoryFilters(RamGb: [32])
        }, null, null);

        Assert.Equal(1, ramResults.TotalCount);
        Assert.Contains(secondBrand, ramResults.Items[0].Title);

        var screenResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.DesktopComputers,
            Category = new CategoryFilters(ScreenInches: [27m])
        }, null, null);

        Assert.Equal(1, screenResults.TotalCount);
        Assert.Contains(secondBrand, screenResults.Items[0].Title);

        var warrantyResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.DesktopComputers,
            Category = new CategoryFilters(Brands: [firstKey], ComputerWarranty: true)
        }, null, null);

        Assert.Equal(2, warrantyResults.TotalCount);

        var noWarrantyResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.DesktopComputers,
            Category = new CategoryFilters(
                Brands: [secondBrand.ToUpperInvariant()], ComputerWarranty: false)
        }, null, null);

        Assert.Equal(1, noWarrantyResults.TotalCount);
        Assert.Contains(secondBrand, noWarrantyResults.Items[0].Title);
    }

    [SkippableFact]
    public async Task Bilgisayar_bileseni_tur_filtresi_sonuclari_daraltir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await using (var seed = fixture.CreateContext())
        {
            var categoryId = await seed.Categories
                .Where(c => c.Slug == CategorySlugs.ComputerComponents)
                .Select(c => (Guid?)c.Id)
                .SingleAsync();

            seed.Listings.AddRange(
                Computer(categoryId, "Testparça", null, null, "gpu", "Ekran Kartı"),
                Computer(categoryId, "Testparça", null, null, "gpu", "Ekran Kartı"),
                Computer(categoryId, "Testparça", null, null, "ram", "RAM"),
                Computer(categoryId, "Başkaparça", null, null, "gpu", "Ekran Kartı"));
            await seed.SaveChangesAsync();
        }

        await using var db = fixture.CreateContext();
        var search = new SearchService(db, Storage());
        var facets = await search.GetFacetsAsync(CategorySlugs.ComputerComponents);

        Assert.Contains(facets.PartTypes,
            option => option.Key == "gpu" && option.Label == "Ekran Kartı" && option.Count == 3);
        Assert.Contains(facets.Brands,
            option => option.Key == "TESTPARÇA" && option.Name == "Testparça" && option.Count == 3);

        var results = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.ComputerComponents,
            Category = new CategoryFilters(PartTypes: ["gpu"])
        }, null, null);

        Assert.Equal(3, results.TotalCount);

        var brandResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.ComputerComponents,
            Category = new CategoryFilters(Brands: ["TESTPARÇA"])
        }, null, null);

        Assert.Equal(3, brandResults.TotalCount);

        var combinedResults = await search.SearchAsync(new SearchViewModel
        {
            CategorySlug = CategorySlugs.ComputerComponents,
            Category = new CategoryFilters(Brands: ["TESTPARÇA"], PartTypes: ["gpu"])
        }, null, null);

        Assert.Equal(2, combinedResults.TotalCount);
    }

    [SkippableFact]
    public async Task Telefon_modelleri_yalnizca_marka_secilince_listelenir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await SeedAsync();

        await using var db = fixture.CreateContext();
        var search = new SearchService(db, Storage());

        // Marka seçilmeden model listesi boş: markasız bir model listesi hem çok uzun olur
        // hem de okunmaz — "iPhone 13" ile "Galaxy A54" yan yana duramaz.
        var withoutBrand = await search.GetFacetsAsync(CategorySlugs.Phones);

        Assert.Equal(SearchFacetKind.Phone, withoutBrand.Kind);
        Assert.Contains(withoutBrand.Brands, brand => brand.Key == BrandKey);
        Assert.Empty(withoutBrand.Models);

        // Marka seçilince yalnızca o markanın modelleri, ilan sayısıyla.
        var selected = await search.GetFacetsAsync(CategorySlugs.Phones, [BrandKey]);

        Assert.Contains(selected.Models, m => m.Name == "T10" && m.Count == 2);
        Assert.Contains(selected.Models, m => m.Name == "T20" && m.Count == 1);
        Assert.DoesNotContain(selected.Models, m => m.Name == "D5");

        // Çok ilanı olan model üstte — otomobildeki sıralamanın aynısı.
        Assert.Equal("T10", selected.Models[0].Name);
    }

    [SkippableFact]
    public async Task Telefon_model_suzgeci_sonuclari_daraltir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await SeedAsync();

        await using var db = fixture.CreateContext();
        var search = new SearchService(db, Storage());

        var filter = new SearchViewModel
        {
            CategorySlug = CategorySlugs.Phones,
            Category = new CategoryFilters(Brands: [BrandKey], Models: ["T20"])
        };

        var results = await search.SearchAsync(filter, null, null);

        Assert.Equal(1, results.TotalCount);
        Assert.Equal($"{Brand} T20", results.Items[0].Title);
    }

    /// <summary>
    /// Aynı koleksiyondaki testler veritabanını paylaşıyor; kayıtlar bir kez eklenir,
    /// ikinci çağrıda mevcutlar kullanılır (sayı doğrulamaları bozulmasın).
    /// </summary>
    private async Task SeedAsync()
    {
        await using var db = fixture.CreateContext();

        if (await db.PhoneDetails.AnyAsync(p => p.Brand == Brand))
        {
            return;
        }

        var category = await db.Categories
            .Where(c => c.Slug == CategorySlugs.Phones)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync();

        db.Listings.AddRange(
            Phone(category, Brand, "T10"),
            Phone(category, Brand, "T10"),
            Phone(category, Brand, "T20"),
            Phone(category, OtherBrand, "D5"));

        await db.SaveChangesAsync();
    }

    private static Listing Phone(Guid? categoryId, string brand, string model) =>
        new()
        {
            Id = SequentialGuid.Create(),
            Title = $"{brand} {model}",
            Description = "test",
            Slug = Slug.From($"{brand}-{model}", 48),
            City = "İstanbul",
            District = "Kadıköy",
            SellerId = Guid.NewGuid(),
            Status = ListingStatus.Yayinda,
            Price = 10_000,
            CategoryId = categoryId,
            Phone = new PhoneDetail
            {
                Brand = brand,
                BrandKey = brand.ToUpperInvariant(),
                Model = model,
                ModelKey = model.ToUpperInvariant(),
                ModelSlug = Slug.From(model, 48),
                Color = "Siyah",
                StorageGb = 128
            }
        };

    private static Listing Computer(
        Guid? categoryId,
        string brand,
        int? ramGb,
        decimal? screenInches,
        string? partType = null,
        string? partTypeLabel = null,
        bool? hasWarranty = null) =>
        new()
        {
            Id = SequentialGuid.Create(),
            Title = $"{brand} masaüstü bilgisayar",
            Description = "test",
            Slug = Slug.From($"{brand}-masaustu", 48),
            City = "İstanbul",
            District = "Kadıköy",
            SellerId = Guid.NewGuid(),
            Status = ListingStatus.Yayinda,
            Price = 20_000,
            CategoryId = categoryId,
            Computer = new ComputerDetail
            {
                Brand = brand,
                BrandKey = brand.ToUpperInvariant(),
                RamGb = ramGb,
                ScreenInches = screenInches,
                PartType = partType,
                PartTypeLabel = partTypeLabel,
                HasWarranty = hasWarranty,
                ConditionScore = 1m
            }
        };

    private static ImageStorage Storage() =>
        new(Options.Create(new ImageStorageOptions
        {
            RootPath = Path.Combine(Path.GetTempPath(), "elden-test")
        }));
}
