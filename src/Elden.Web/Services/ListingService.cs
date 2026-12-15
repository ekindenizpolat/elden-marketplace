using System.Globalization;
using System.Text.Json;
using Elden.Web.Data;
using Elden.Web.Formatting;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NetTopologySuite.Geometries;

namespace Elden.Web.Services;

/// <summary>Ana sayfa (1a) ve ilan detayı (1d).</summary>
public class ListingService(
    EldenDbContext db, AccountService accounts, ImageStorage storage, IMemoryCache cache)
{
    private static readonly CultureInfo Culture = new("tr-TR");

    /// <summary>Ana sayfadaki her şeritte kaç kart var.</summary>
    private const int StripSize = 4;

    /// <summary>
    /// Aynı ziyaretçinin aynı ilanı bu süre içinde tekrar açması sayaca yansımaz —
    /// yenile tuşu ya da geri/ileri gezinmesi sayıyı şişirmesin.
    /// </summary>
    private static readonly TimeSpan ViewWindow = TimeSpan.FromMinutes(30);

    private const string ViewCacheKeyPrefix = "view:";

    /// <summary>
    /// Ana sayfa (1a). "Yakınında" şeridi kullanıcının seçtiği il/ilçedeki ilanları gösterir;
    /// konum seçilmemişse şerit boş döner ve ekran bunun yerine seçim çağrısı basar.
    /// <paramref name="centre"/> yalnızca kartlardaki mesafe yazısı için — süzgeç değil.
    /// </summary>
    public async Task<HomePageDto> GetHomePageAsync(
        UserLocation location,
        (double Latitude, double Longitude)? centre = null,
        CancellationToken cancellationToken = default)
    {
        var origin = centre is { } c ? Geo.CreatePoint(c.Longitude, c.Latitude) : null;
        var published = db.Listings.AsNoTracking().Where(l => l.Status == ListingStatus.Yayinda);

        // Öne çıkarma süresi dolmuş mu, sorgu anında karşılaştırılır — ayrı temizlik işi yok.
        var featuredNow = DateTime.UtcNow;

        var categoryRows = await db.Categories
            .AsNoTracking()
            .Where(c => c.Slug == CategorySlugs.Cars
                || c.Slug == CategorySlugs.Phones
                || c.Slug == CategorySlugs.Electronics
                || c.Slug == CategorySlugs.Computers
                || c.Slug == CategorySlugs.DesktopComputers
                || c.Slug == CategorySlugs.LaptopComputers
                || c.Slug == CategorySlugs.ComputerComponents
                || c.Slug == CategorySlugs.AndroidPhones
                || c.Slug == CategorySlugs.IPhones)
            .Select(c => new HomeCategoryTile(
                c.Slug == CategorySlugs.Cars ? "Araba" : c.Name,
                c.Slug,
                published.Count(l => l.Category!.Slug == c.Slug || l.Category.Slug.StartsWith(c.Slug + "/"))))
            .ToListAsync(cancellationToken);

        var categoryOrder = new[]
        {
            CategorySlugs.Cars,
            CategorySlugs.Electronics,
            CategorySlugs.Phones,
            CategorySlugs.AndroidPhones,
            CategorySlugs.IPhones,
            CategorySlugs.Computers,
            CategorySlugs.DesktopComputers,
            CategorySlugs.LaptopComputers,
            CategorySlugs.ComputerComponents
        };
        var categories = categoryOrder
            .Select(slug => categoryRows.Single(c => c.Slug == slug))
            .ToList();

        var popularCategories = categoryRows
            .Where(c => c.Slug != CategorySlugs.Electronics)
            .OrderByDescending(c => c.ListingCount)
            .ThenBy(c => c.Name)
            .Take(4)
            .ToList();

        // Konum metni resmî yazıma çekilmiş durumda (bkz. LocationSeeder), bu yüzden
        // eşitlik güvenli: "Kadıköy" seçimi "kadikoy" yazan bir ilanı kaçırmaz.
        var nearby = location.IsEmpty
            ? []
            : await Project(InLocation(published, location)
                    .OrderByDescending(l => l.FeaturedUntil != null && l.FeaturedUntil > featuredNow)
                    .ThenByDescending(l => l.BumpedAt ?? l.CreatedAt)
                    .Take(StripSize), origin)
                .ToListAsync(cancellationToken);

        var nearbyIds = nearby.Select(n => n.Id).ToList();

        // Aynı kart iki şeritte görünmesin.
        var newest = await Project(published
                .Where(l => !nearbyIds.Contains(l.Id))
                .OrderByDescending(l => l.CreatedAt)
                .Take(StripSize), origin)
            .ToListAsync(cancellationToken);

        return new HomePageDto(
            categories,
            popularCategories,
            nearby.Select(ToCard).ToList(),
            newest.Select(ToCard).ToList(),
            location);
    }

    /// <summary>
    /// Seçili il/ilçedeki ilanlar. İlçe seçilmemişse il yeter — merkezi bölünmüş
    /// büyükşehirlerde ilçesi boş kalan ilanlar da böylece il süzgecinde görünür.
    /// </summary>
    private static IQueryable<Listing> InLocation(IQueryable<Listing> listings, UserLocation location) =>
        location.HasDistrict
            ? listings.Where(l => l.City == location.City && l.District == location.District)
            : listings.Where(l => l.City == location.City);

    /// <summary>
    /// İlan görüntülenmesini sayar (1d). Satıcının kendi ilanına bakması sayılmaz — sayaç
    /// ilgiyi ölçer, sahibin sayfayı kaç kez açtığını değil. Aynı ziyaretçi
    /// <see cref="ViewWindow"/> boyunca bir kez sayılır.
    ///
    /// Taslak dışındaki her durum sayılır: satılmış ya da süresi dolmuş ilanın sayfası da
    /// açılabiliyor, o trafik satıcının istatistiğine dahildir.
    /// </summary>
    /// <param name="viewerId">Oturum açmışsa kullanıcı kimliği; sayaç sahibi ayıklamak için.</param>
    /// <param name="viewerKey">Ziyaretçiyi ayırt eden anahtar (kullanıcı kimliği ya da IP).</param>
    /// <returns>Sayaç arttıysa <c>true</c>.</returns>
    public async Task<bool> RegisterViewAsync(
        Guid listingId, Guid? viewerId, string viewerKey, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"{ViewCacheKeyPrefix}{listingId}:{viewerKey}";

        if (cache.TryGetValue(cacheKey, out _))
        {
            return false;
        }

        // Önce işaretlenir: aynı anda gelen iki istek tek sayılsın.
        cache.Set(cacheKey, true, ViewWindow);

        // Tek UPDATE; satırı belleğe çekmeden artırır, UpdatedAt'e dokunmaz (içerik değişmedi).
        var updated = await db.Listings
            .Where(l => l.Id == listingId
                        && l.Status != ListingStatus.Taslak
                        && (viewerId == null || l.SellerId != viewerId))
            .ExecuteUpdateAsync(
                s => s.SetProperty(l => l.ViewCount, l => l.ViewCount + 1),
                cancellationToken);

        return updated > 0;
    }

    /// <summary>İlan detayı (1d). Rota /ilan/{slug}-{id} olduğu için kimlik id'dir, slug yalnızca okunurluk.</summary>
    public async Task<ListingDetailDto?> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings
            .AsNoTracking()
            .Include(l => l.Category)
            .Include(l => l.Car)
            .Include(l => l.Phone)
            .Include(l => l.Computer)
            .Include(l => l.Import)
            .Include(l => l.Photos)
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

        // Taslak hiç yayınlanmadı; yönetimin kaldırdığı ilan ise yayından çıkarıldı —
        // ikisi de herkese açık adreste durmamalı. Satıcı ilanını "İlanlarım" ekranında,
        // gerekçesiyle birlikte görmeye devam eder.
        if (listing is null || listing.Status is ListingStatus.Taslak or ListingStatus.Reddedildi)
        {
            return null;
        }

        var breadcrumb = await BuildBreadcrumbAsync(listing.CategoryId, cancellationToken);
        var seller = await BuildSellerAsync(listing.SellerId, listing, cancellationToken);

        // Benzer ilanlar: aynı kategoride, fiyatça en yakın dört ilan (1d alt şeridi).
        var similar = await db.Listings
            .AsNoTracking()
            .Where(l => l.CategoryId == listing.CategoryId
                        && l.Id != listing.Id
                        && l.Status == ListingStatus.Yayinda)
            .OrderBy(l => l.Price > listing.Price ? l.Price - listing.Price : listing.Price - l.Price)
            .Take(4)
            .Select(l => new
            {
                l.Id, l.Slug, l.Title, l.Price, l.City, l.District, l.Condition, l.CreatedAt,
                ImageCount = l.Import == null ? 0 : l.Import.ImageCount,
                CoverKey = l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var photos = listing.Photos
            .OrderBy(p => p.Order)
            .Select(p => new ListingImageDto(
                storage.GetUrl(p.StorageKey, ImageSize.Thumb),
                storage.GetUrl(p.StorageKey, ImageSize.Detail)))
            .ToList();

        return new ListingDetailDto(
            listing.Id,
            listing.Slug,
            listing.Title,
            listing.Description,
            listing.Price,
            listing.IsNegotiable,
            DisplayCondition(listing),
            listing.Delivery,
            listing.City,
            listing.District,
            listing.CreatedAt,
            listing.ViewCount,
            // Gerçek fotoğraf yoksa kaynaktaki sayı kadar yer tutucu çizilir.
            photos.Count > 0 ? photos.Count : listing.Import?.ImageCount ?? 0,
            photos,
            breadcrumb,
            BuildSpecs(listing),
            seller,
            similar.Select(s => new ListingCardDto(
                    s.Id, s.Slug, s.Title, s.Price, s.City, s.District, s.Condition, s.CreatedAt,
                    s.ImageCount, null,
                    s.CoverKey == null ? null : storage.GetUrl(s.CoverKey, ImageSize.Card)))
                .ToList(),
            BuildCarPanels(listing.Car),
            listing.Status,
            listing.Car is not null || listing.Phone is not null || listing.Computer is not null);
    }

    private static CarPanelDiagramViewModel? BuildCarPanels(CarDetail? car)
    {
        if (car is null)
        {
            return null;
        }

        var labels = new (string Key, string Label)[]
        {
            ("frontBumper", "Ön tampon"), ("hood", "Motor kaputu"), ("roof", "Tavan"),
            ("rearBumper", "Arka tampon"), ("trunk", "Bagaj kapağı"),
            ("leftFrontFender", "Sol ön çamurluk"), ("leftFrontDoor", "Sol ön kapı"),
            ("leftRearDoor", "Sol arka kapı"), ("leftRearFender", "Sol arka çamurluk"),
            ("rightFrontFender", "Sağ ön çamurluk"), ("rightFrontDoor", "Sağ ön kapı"),
            ("rightRearDoor", "Sağ arka kapı"), ("rightRearFender", "Sağ arka çamurluk")
        };

        var saved = new Dictionary<string, CarPanelCondition>();

        if (!string.IsNullOrWhiteSpace(car.PanelConditionsJson))
        {
            try
            {
                saved = JsonSerializer.Deserialize<Dictionary<string, CarPanelCondition>>(
                    car.PanelConditionsJson) ?? [];
            }
            catch (JsonException)
            {
                // Eski/bozuk parça verisinde şema yine görünür; yanlış durum gösterilmez.
            }
        }

        return new CarPanelDiagramViewModel(labels
            .Select(panel => new CarPanelItemDto(
                panel.Key, panel.Label,
                saved.TryGetValue(panel.Key, out var condition) ? condition : null))
            .ToList());
    }

    /// <summary>Kategori zinciri: kök → yaprak. Kategorisiz ilan (taslaktan gelme) boş döner.</summary>
    public async Task<IReadOnlyList<CategoryCrumb>> BuildBreadcrumbAsync(
        Guid? categoryId, CancellationToken cancellationToken = default)
    {
        if (categoryId is null)
        {
            return [];
        }

        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);
        var crumbs = new List<CategoryCrumb>();

        var current = categories.GetValueOrDefault(categoryId.Value);

        while (current is not null)
        {
            crumbs.Insert(0, new CategoryCrumb(current.Name, current.Slug));
            current = current.ParentId is { } parentId ? categories.GetValueOrDefault(parentId) : null;
        }

        return crumbs;
    }

    private async Task<SellerCardDto> BuildSellerAsync(Guid sellerId, Listing listing, CancellationToken cancellationToken)
    {
        var activeCount = await db.Listings
            .CountAsync(l => l.SellerId == sellerId && l.Status == ListingStatus.Yayinda, cancellationToken);

        var reviews = await db.Reviews
            .Where(r => r.SellerId == sellerId)
            .Select(r => (int?)r.Rating)
            .ToListAsync(cancellationToken);

        // Değerlendirme tablosu boşsa, içe aktarılan ilandaki satıcı puanı gösterilir.
        var rating = reviews.Count > 0
            ? (decimal?)Math.Round(reviews.Average(r => r!.Value), 1)
            : listing.Import?.SellerRating;

        var summary = (await accounts.GetUserSummariesAsync([sellerId], cancellationToken))
            .GetValueOrDefault(sellerId);

        return new SellerCardDto(
            sellerId,
            summary?.DisplayName ?? "Satıcı",
            summary?.Initials ?? "S",
            summary?.AvatarUrl,
            summary?.CreatedAt ?? listing.CreatedAt,
            rating,
            reviews.Count,
            activeCount);
    }

    /// <summary>1d'deki künye hücreleri. Kategoriye göre değişir; boş alan hücre açmaz.</summary>
    private static IReadOnlyList<ListingSpec> BuildSpecs(Listing listing)
    {
        var specs = new List<ListingSpec>
        {
            new("İlan No", listing.ListingNumber),
            new("İlan Tarihi", listing.CreatedAt.ToLocalTime().ToString("dd MMMM yyyy", Culture))
        };

        if (DisplayCondition(listing) is { } condition)
        {
            specs.Add(new ListingSpec("Durum", Turkish.Condition(condition)));
        }

        if (listing.Car is { } car)
        {
            specs.Add(new ListingSpec("Marka", car.Brand));
            specs.Add(new ListingSpec("Seri", ValueOrNotSpecified(car.Series)));
            specs.Add(new ListingSpec("Model", car.Model));
            specs.Add(new ListingSpec("Donanım", ValueOrNotSpecified(car.Trim)));
            specs.Add(new ListingSpec("Yıl", car.ModelYear.ToString(Culture)));
            specs.Add(new ListingSpec("Kilometre", car.Km.ToString("N0", Culture) + " km"));
            specs.Add(new ListingSpec("Yakıt", Turkish.Fuel(car.Fuel, car.HasLpg)));
            specs.Add(new ListingSpec("Vites", car.Transmission.ToString()));
            specs.Add(new ListingSpec("Kasa tipi", car.BodyType));
            specs.Add(new ListingSpec("Renk", car.Color));
            specs.Add(new ListingSpec("Çekiş", Turkish.Drivetrain(car.Drivetrain)));

            specs.Add(new ListingSpec("Ağır hasar kayıtlı", car.HasHeavyDamageRecord ? "Evet" : "Hayır"));
            specs.Add(new ListingSpec("Boyasız parça", $"{car.PanelsOriginal} / {car.PanelsDeclared}"));
            specs.Add(new ListingSpec("Takas", car.AcceptsTradeIn ? "Evet" : "Hayır"));
        }

        if (listing.Phone is { } phone)
        {
            // Otomobildeki gibi satır satır künye. Her ilanda bulunan alanlar boş olsa da
            // yazılır ("Belirtilmemiş"), böylece iki ilan yan yana karşılaştırılabilir.
            specs.Add(new ListingSpec("Marka", phone.Brand));
            specs.Add(new ListingSpec("Model", phone.Model));
            specs.Add(new ListingSpec("Depolama",
                phone.StorageGb is { } gigabytes ? Turkish.Storage(gigabytes) : NotSpecified));
            specs.Add(new ListingSpec("Renk", ValueOrNotSpecified(phone.Color)));
            specs.Add(new ListingSpec("Batarya sağlığı",
                phone.BatteryPctLow is { } low && phone.BatteryPctHigh is { } high
                    ? $"%{low}–%{high}"
                    : NotSpecified));
            specs.Add(new ListingSpec("Garanti", Turkish.Warranty(phone.Warranty)));

            // Donanım künyesi model kataloğundan geliyor; aktarılan ilanların çoğunda yok.
            // Bilinmeyeni "Belirtilmemiş" diye sıralamak künyeyi boş satır duvarına
            // çevirdiği için bu satırlar yalnızca değer varken çıkar.
            if (phone.ScreenInches is { } screen)
            {
                specs.Add(new ListingSpec("Ekran", screen.ToString("0.#", Culture) + "″"));
            }

            if (phone.BatteryMah is { } battery)
            {
                specs.Add(new ListingSpec("Batarya", battery.ToString("N0", Culture) + " mAh"));
            }

            if (phone.FastChargeW is { } watt)
            {
                specs.Add(new ListingSpec("Hızlı şarj", $"{watt} W"));
            }

            if (phone.CameraMp is { } camera)
            {
                specs.Add(new ListingSpec("Kamera", camera.ToString("0.#", Culture) + " MP"));
            }

            if (phone.Has5g is { } fiveG)
            {
                specs.Add(new ListingSpec("5G", fiveG ? "Var" : "Yok"));
            }

            if (phone.Supports45g is { } fourAndHalfG)
            {
                specs.Add(new ListingSpec("4.5G", fourAndHalfG ? "Var" : "Yok"));
            }

            if (phone.HasWirelessCharging is { } wireless)
            {
                specs.Add(new ListingSpec("Kablosuz şarj", wireless ? "Var" : "Yok"));
            }
        }

        if (listing.Computer is { } computer)
        {
            specs.Add(new ListingSpec("Marka", computer.Brand));

            if (!string.IsNullOrWhiteSpace(computer.PartTypeLabel))
            {
                specs.Add(new ListingSpec("Bileşen türü", computer.PartTypeLabel));
            }

            if (computer.RamGb is { } ram)
            {
                specs.Add(new ListingSpec("RAM", $"{ram:N0} GB"));
            }

            if (computer.ScreenInches is { } screen)
            {
                specs.Add(new ListingSpec("Ekran", screen.ToString("0.#", Culture) + "″"));
            }

            if (computer.CapacityGb is { } capacity)
            {
                specs.Add(new ListingSpec("Kapasite", Turkish.Storage(capacity)));
            }

            if (!string.IsNullOrWhiteSpace(computer.Connection))
            {
                specs.Add(new ListingSpec("Bağlantı", computer.Connection));
            }

            if (computer.HasWarranty is { } warranty)
            {
                specs.Add(new ListingSpec("Garanti", warranty ? "Var" : "Yok"));
            }
        }

        specs.Add(new ListingSpec("Teslimat", Turkish.Delivery(listing.Delivery)));

        return specs;
    }

    /// <summary>
    /// Otomobil ilanlarında yalnızca iki durum vardır. Eski katalog kayıtlarındaki
    /// "sıfır ayarında / az kullanılmış / iyi durumda" değerleri kullanılmış aracı
    /// anlattığı için ilan detayında "İkinci el" olarak birleştirilir.
    /// </summary>
    private static ListingCondition? DisplayCondition(Listing listing) =>
        listing.Car is null || listing.Condition is null
            ? listing.Condition
            : listing.Condition == ListingCondition.Sifir
                ? ListingCondition.Sifir
                : ListingCondition.IkinciEl;

    /// <summary>Künyede boş bırakılan alanın karşılığı — satır yine görünür.</summary>
    private const string NotSpecified = "Belirtilmedi";

    private static string ValueOrNotSpecified(string? value) =>
        string.IsNullOrWhiteSpace(value) ? NotSpecified : value;

    private sealed record Row(
        Guid Id, string Slug, string Title, decimal Price, string City, string District,
        ListingCondition? Condition, DateTime CreatedAt, int ImageCount, double? Distance,
        bool IsFeatured, string? CoverKey);

    /// <summary><paramref name="origin"/> yoksa (konum seçilmemişse) mesafe yazısı da yoktur.</summary>
    private static IQueryable<Row> Project(IQueryable<Listing> listings, Point? origin)
    {
        var now = DateTime.UtcNow;

        return listings.Select(l => new Row(
            l.Id, l.Slug, l.Title, l.Price, l.City, l.District, l.Condition, l.CreatedAt,
            l.Import == null ? 0 : l.Import.ImageCount,
            origin == null || l.Location == null ? (double?)null : l.Location.Distance(origin) / 1000,
            l.FeaturedUntil != null && l.FeaturedUntil > now,
            l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()));
    }

    private ListingCardDto ToCard(Row r) =>
        new(r.Id, r.Slug, r.Title, r.Price, r.City, r.District, r.Condition, r.CreatedAt,
            r.ImageCount, r.Distance,
            r.CoverKey == null ? null : storage.GetUrl(r.CoverKey, ImageSize.Card),
            r.IsFeatured);
}
