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
/// İlan verme akışının veritabanına dokunan kuralları. Buradaki üç senaryo da
/// geliştirme sırasında gerçekten kırıldı; testler onları sabitliyor.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class DraftServiceTests(DatabaseFixture fixture)
{
    [Fact]
    public void Arac_katalogu_marka_seri_model_hiyerarsisini_korur()
    {
        using var db = fixture.CreateContext();
        var catalog = CreateService(db).GetCarCatalog();

        Assert.Contains("Alfa Romeo", catalog.Brands);
        Assert.Contains("Stelvio", catalog.SeriesFor("Alfa Romeo"));
        Assert.Contains("2.0 Turbo", catalog.ModelsFor("Alfa Romeo", "Stelvio"));
        Assert.Contains("M Sport", catalog.TrimsFor("BMW", "3 Serisi", "320i"));
        Assert.Contains("Standart", catalog.TrimsFor("BMW", "3 Serisi", "320i"));
        Assert.Contains("Progression", catalog.TrimsFor("Alfa Romeo", "147", "1.6 T.Spark"));
        Assert.DoesNotContain(catalog.Brands, string.IsNullOrWhiteSpace);
    }

    /// <summary>
    /// Telefon listeleri de artık gömülü katalogdan geliyor: hiç ilan olmayan bir kurulumda
    /// bile marka ve model seçilebilmeli. Eskiden liste yalnızca veritabanındaki ilanlardan
    /// türetiliyordu, boş kurulumda açılır listeler boş çıkıyordu.
    /// </summary>
    [SkippableFact]
    public async Task Telefon_katalogu_dosyadan_gelir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        await using var db = fixture.CreateContext();
        var catalog = await CreateService(db).GetPhoneCatalogAsync();

        Assert.Contains("Apple", catalog.Brands);
        Assert.Contains("Samsung", catalog.Brands);
        Assert.Contains("iPhone 15 Pro Max", catalog.ModelsFor("Apple"));
        Assert.Contains("Galaxy S24 Ultra", catalog.ModelsFor("Samsung"));
        Assert.Contains("Siyah", catalog.Colors);
        Assert.Contains(256, catalog.Storages);

        // "Diğer" seçiciye ayrıca ekleniyor; listeye ikinci kez girmemeli.
        Assert.DoesNotContain("Diğer", catalog.Brands);
        Assert.DoesNotContain(catalog.Brands, string.IsNullOrWhiteSpace);
    }

    [SkippableFact]
    public async Task Bilgisayar_elektronik_altinda_genel_ilan_olarak_calismaya_hazirdir()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        var computers = await CategoryIdAsync(CategorySlugs.Computers);
        Assert.NotNull(computers);

        await using var db = fixture.CreateContext();
        var category = await db.Categories
            .Include(c => c.Parent)
            .SingleAsync(c => c.Slug == CategorySlugs.Computers);

        Assert.Equal("Bilgisayar", category.Name);
        Assert.Equal(CategorySlugs.Electronics, category.Parent?.Slug);

        var childSlugs = await db.Categories
            .Where(c => c.ParentId == category.Id)
            .OrderBy(c => c.SortOrder)
            .Select(c => c.Slug)
            .ToListAsync();
        Assert.Equal(
            [CategorySlugs.DesktopComputers, CategorySlugs.LaptopComputers, CategorySlugs.ComputerComponents],
            childSlugs);

        var service = CreateService(db);
        var draft = await service.GetOrCreateDraftAsync(seller);
        var saved = await service.SaveDetailsAsync(
            seller,
            "Oyuncu bilgisayarı",
            computers,
            ListingCondition.IkinciEl,
            "Temiz kullanıldı.",
            new Dictionary<string, string?>
            {
                // Tarayıcıda kategori değiştirilirken önceki telefon alanları gönderilse bile
                // bilgisayar ilanına PhoneDetail yazılmamalı.
                ["phone.brand"] = "Apple",
                ["phone.model"] = "iPhone 15"
            });

        Assert.True(saved.Succeeded);
        Assert.False(await db.PhoneDetails.AnyAsync(p => p.ListingId == draft!.Id));

        var reloaded = await service.GetOrCreateDraftAsync(seller);
        Assert.Equal(CategorySlugs.Computers, reloaded!.CategoryPath.Last().Slug);
        Assert.Empty(reloaded.CategoryFields);
    }

    [SkippableFact]
    public async Task Bilgisayar_alt_dallari_form_seceneklerini_gosterir_ve_kaydeder()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var laptopCategory = await CategoryIdAsync(CategorySlugs.LaptopComputers);
        var componentCategory = await CategoryIdAsync(CategorySlugs.ComputerComponents);

        await using (var seed = fixture.CreateContext())
        {
            seed.Listings.AddRange(
                NewComputerListing(laptopCategory, "Formmarka", 24, 16.1m),
                NewComputerListing(
                    componentCategory, "Parçamarka", null, null, "testgpu", "Test ekran kartı"));
            await seed.SaveChangesAsync();
        }

        var seller = Guid.NewGuid();
        await using var db = fixture.CreateContext();
        var service = CreateService(db);

        var laptopCatalog = await service.GetComputerCatalogAsync(CategorySlugs.LaptopComputers);
        Assert.Contains("Formmarka", laptopCatalog.Brands);
        Assert.Contains(24, laptopCatalog.RamOptions);
        Assert.Contains(16.1m, laptopCatalog.ScreenOptions);
        Assert.Empty(laptopCatalog.PartTypes);

        var draft = await service.GetOrCreateDraftAsync(seller);
        var laptopSaved = await service.SaveDetailsAsync(
            seller, "Formmarka dizüstü", laptopCategory, ListingCondition.IyiDurumda, "Temiz kullanıldı.",
            new Dictionary<string, string?>
            {
                ["computer.brand"] = "Formmarka",
                ["computer.ram"] = "24",
                ["computer.screen"] = "16.1",
                ["computer.warranty"] = "true"
            });

        Assert.True(laptopSaved.Succeeded);

        await using (var laptopCheck = fixture.CreateContext())
        {
            var computer = await laptopCheck.ComputerDetails.SingleAsync(row => row.ListingId == draft!.Id);
            Assert.Equal("Formmarka", computer.Brand);
            Assert.Equal(24, computer.RamGb);
            Assert.Equal(16.1m, computer.ScreenInches);
            Assert.True(computer.HasWarranty);
            Assert.Null(computer.PartType);
        }

        var laptopDraft = await service.GetOrCreateDraftAsync(seller);
        Assert.Equal(
            ["computer.brand", "computer.ram", "computer.screen", "computer.warranty"],
            laptopDraft!.CategoryFields.Select(field => field.Name));

        var componentCatalog = await service.GetComputerCatalogAsync(CategorySlugs.ComputerComponents);
        Assert.Contains(componentCatalog.PartTypes,
            option => option.Value == "testgpu" && option.Label == "Test ekran kartı");

        var componentSaved = await service.SaveDetailsAsync(
            seller, "Parçamarka ekran kartı", componentCategory, ListingCondition.IyiDurumda, "Sorunsuz çalışıyor.",
            new Dictionary<string, string?>
            {
                ["computer.type"] = "testgpu",
                ["computer.brand"] = "Parçamarka",
                ["computer.warranty"] = "false"
            });

        Assert.True(componentSaved.Succeeded);

        await using var componentCheck = fixture.CreateContext();
        var component = await componentCheck.ComputerDetails.SingleAsync(row => row.ListingId == draft!.Id);
        Assert.Equal("Parçamarka", component.Brand);
        Assert.Equal("testgpu", component.PartType);
        Assert.Equal("Test ekran kartı", component.PartTypeLabel);
        Assert.False(component.HasWarranty);
        Assert.Null(component.RamGb);
        Assert.Null(component.ScreenInches);
    }

    /// <summary>
    /// Dosya tabandır, son söz değil: içe aktarılmış ya da elle yazılmış gerçek bir ürün
    /// katalogda olmasa da açılır listede kalmalı — yoksa o ilanın markası düzenleme
    /// ekranında "Diğer"e düşerdi.
    /// </summary>
    [SkippableFact]
    public async Task Telefon_katalogu_veritabanindaki_urunleri_de_ekler()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var phones = await CategoryIdAsync(CategorySlugs.Phones);

        await using (var db = fixture.CreateContext())
        {
            db.Listings.Add(NewListing(phones, ListingStatus.Yayinda, "Panasonic", "Toughbook X"));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext();
        var catalog = await CreateService(read).GetPhoneCatalogAsync();

        Assert.Contains("Panasonic", catalog.Brands);
        Assert.Contains("Toughbook X", catalog.ModelsFor("Panasonic"));

        // Dosyadan gelenler de yerinde: iki kaynak birleşiyor, biri diğerini silmiyor.
        Assert.Contains("Apple", catalog.Brands);
    }

    [SkippableFact]
    public async Task Ayni_anda_iki_kayit_detay_satirini_ikilemez()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        var phones = await CategoryIdAsync(CategorySlugs.Phones);
        Guid draftId;

        await using (var db = fixture.CreateContext())
        {
            draftId = (await CreateService(db).GetOrCreateDraftAsync(seller))!.Id;
        }

        var fields = new Dictionary<string, string?> { ["phone.brand"] = "Apple", ["phone.model"] = "iPhone 13" };

        // İki ayrı bağlam, aynı taslak: ikisi de phone_details satırını oluşturmaya çalışır.
        // Kaybeden istek eskiden birincil anahtar ihlaliyle 500 veriyordu.
        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();

        var saves = await Task.WhenAll(
            CreateService(first).SaveDetailsAsync(seller, "iPhone", phones, null, "açıklama", fields),
            CreateService(second).SaveDetailsAsync(seller, "iPhone", phones, null, "açıklama", fields));

        Assert.All(saves, save => Assert.True(save.Succeeded));

        await using var check = fixture.CreateContext();
        Assert.Equal(1, await check.PhoneDetails.CountAsync(p => p.ListingId == draftId));
    }

    [SkippableFact]
    public async Task Satici_basina_tek_acik_taslak_olur()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();

        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();

        // Eşzamanlı ilk ziyaret: ikisi de "taslak yok" görüp yeni açmaya kalkar.
        var drafts = await Task.WhenAll(
            CreateService(first).GetOrCreateDraftAsync(seller),
            CreateService(second).GetOrCreateDraftAsync(seller));

        Assert.All(drafts, draft => Assert.NotNull(draft));

        await using var check = fixture.CreateContext();
        Assert.Equal(1, await check.Listings.CountAsync(l => l.SellerId == seller && l.Status == ListingStatus.Taslak));
    }

    [SkippableFact]
    public async Task Silinen_taslak_ilan_ver_akimina_geri_donmez()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        Guid deletedId;

        await using (var db = fixture.CreateContext())
        {
            var service = CreateService(db);
            deletedId = (await service.GetOrCreateDraftAsync(seller))!.Id;

            var deleted = await service.DeleteDraftAsync(seller);

            Assert.True(deleted.Succeeded);
            Assert.False(await db.Listings.AnyAsync(listing => listing.Id == deletedId));
        }

        await using (var db = fixture.CreateContext())
        {
            var next = await CreateService(db).GetOrCreateDraftAsync(seller);

            Assert.NotNull(next);
            Assert.NotEqual(deletedId, next.Id);
        }
    }

    [SkippableFact]
    public async Task Yayinlanmis_ilan_taslak_silme_ucundan_silinmez()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        var phones = await CategoryIdAsync(CategorySlugs.Phones);
        var listing = NewListing(phones, ListingStatus.Yayinda, "Apple", "iPhone 13");
        listing.SellerId = seller;

        await using var db = fixture.CreateContext();
        db.Listings.Add(listing);
        await db.SaveChangesAsync();

        var deleted = await CreateService(db).DeleteDraftAsync(seller, listing.Id);

        Assert.False(deleted.Succeeded);
        Assert.True(await db.Listings.AnyAsync(row => row.Id == listing.Id));
    }

    [SkippableFact]
    public async Task Telefon_katalogu_taslaklari_icermez()
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var phones = await CategoryIdAsync(CategorySlugs.Phones);

        await using (var db = fixture.CreateContext())
        {
            // Yayındaki ilan katalogda görünür.
            db.Listings.Add(NewListing(phones, ListingStatus.Yayinda, "Apple", "iPhone 13"));

            // Taslaktaki uydurma değer görünmemeli: yoksa birinin yazdığı her şey
            // bir sonraki kullanıcının açılır listesine düşer.
            db.Listings.Add(NewListing(phones, ListingStatus.Taslak, "Apple", "iPhone 17 Ultra"));

            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext();
        var catalog = await CreateService(read).GetPhoneCatalogAsync();

        Assert.Contains("iPhone 13", catalog.ModelsFor("Apple"));
        Assert.DoesNotContain("iPhone 17 Ultra", catalog.ModelsFor("Apple"));
    }

    /// <summary>
    /// 5G açılır listesi üç durumu da taşımalı. İşaret kutusuyken "Yok" yazılamıyordu:
    /// işaretsiz kutu her zaman "bilinmiyor" olarak kaydediliyordu.
    /// </summary>
    [SkippableTheory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData(null, null)]
    public async Task Telefon_5g_alani_uc_durumu_da_kaydeder(string? posted, bool? expected)
    {
        Skip.IfNot(fixture.Available, DatabaseFixture.SkipReason);

        var seller = Guid.NewGuid();
        var phones = await CategoryIdAsync(CategorySlugs.Phones);

        await using var db = fixture.CreateContext();
        var draft = await CreateService(db).GetOrCreateDraftAsync(seller);

        var saved = await CreateService(db).SaveDetailsAsync(
            seller, "iPhone 15", phones, null, "açıklama",
            new Dictionary<string, string?>
            {
                ["phone.brand"] = "Apple",
                ["phone.model"] = "iPhone 15",
                ["phone.5g"] = posted
            });

        Assert.True(saved.Succeeded);

        await using var check = fixture.CreateContext();
        var phone = await check.PhoneDetails.SingleAsync(p => p.ListingId == draft!.Id);

        Assert.Equal(expected, phone.Has5g);
    }

    private static Listing NewListing(Guid? categoryId, ListingStatus status, string brand, string model) =>
        new()
        {
            Title = model, Description = "test", Slug = "test",
            City = "İstanbul", District = "Kadıköy",
            SellerId = Guid.NewGuid(), Status = status, Price = 1000,
            CategoryId = categoryId,
            Phone = new PhoneDetail
            {
                Brand = brand, BrandKey = brand.ToUpperInvariant(),
                Model = model, ModelKey = model.ToUpperInvariant(),
                ModelSlug = Elden.Web.Helpers.Slug.From(model, 48),
                Color = "Siyah", StorageGb = 128
            }
        };

    private static Listing NewComputerListing(
        Guid? categoryId,
        string brand,
        int? ramGb,
        decimal? screenInches,
        string? partType = null,
        string? partTypeLabel = null) =>
        new()
        {
            Title = $"{brand} bilgisayar",
            Description = "test",
            Slug = Elden.Web.Helpers.Slug.From($"{brand}-bilgisayar"),
            City = "İstanbul",
            District = "Kadıköy",
            SellerId = Guid.NewGuid(),
            Status = ListingStatus.Yayinda,
            Price = 10_000,
            CategoryId = categoryId,
            Computer = new ComputerDetail
            {
                Brand = brand,
                BrandKey = brand.ToUpperInvariant(),
                RamGb = ramGb,
                ScreenInches = screenInches,
                PartType = partType,
                PartTypeLabel = partTypeLabel
            }
        };

    private async Task<Guid?> CategoryIdAsync(string slug)
    {
        await using var db = fixture.CreateContext();

        return await db.Categories.Where(c => c.Slug == slug).Select(c => (Guid?)c.Id).FirstOrDefaultAsync();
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
