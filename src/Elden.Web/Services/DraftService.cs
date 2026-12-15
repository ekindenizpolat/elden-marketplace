using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elden.Web.Data;
using Elden.Web.Formatting;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Elden.Web.Services;

/// <summary>
/// İlan verme akışı (1f): fotoğraflar → detaylar → fiyat &amp; konum.
/// <c>listingId</c> dolu geçilirse akış taslak yerine o ilanı düzenler (durum fark etmez);
/// sahiplik her yolda doğrulanır.
/// </summary>
public class DraftService(
    EldenDbContext db,
    ImageStorage storage,
    FavoriteService favorites,
    LocationService locations,
    CheckoutService checkout,
    IMemoryCache cache)
{
    /// <summary>
    /// Başvuru verisi önbelleği. Telefon kataloğu ilan verme akışının her adımında
    /// okunuyor ve yalnızca içe aktarma aracı çalışınca değişir. Süre sonu konur ki
    /// aktarım sonrası uygulama yeniden başlatılmasın.
    /// (İl/ilçe listesi artık <see cref="LocationService"/>'te — nav ve arama da okuyor.)
    /// </summary>
    private static readonly TimeSpan CatalogLifetime = TimeSpan.FromMinutes(30);

    private const string PhoneCatalogCacheKey = "phone-catalog";
    private const string ComputerCatalogCachePrefix = "computer-catalog:";

    /// <summary>Bir ilana en fazla kaç fotoğraf eklenebilir.</summary>
    public const int MaxPhotos = 12;

    /// <summary>İlan yayında kalma süresi; dolunca süresi dolmuşa çekilir. Tekrar yayınlama da kullanır.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(60);

    /// <summary>İstek başına bir kez okunur; bkz. <see cref="GetPhoneCatalogAsync"/>.</summary>
    private PhoneCatalogDto? phoneCatalog;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Lazy<CarCatalogDto> CarCatalog = new(LoadCarCatalog);
    private static readonly Lazy<PhoneSeedCatalog> PhoneSeed = new(LoadPhoneSeed);

    /// <summary>
    /// Listeler Türkçe harmanlamayla sıralanır ve karşılaştırılır: "İ" ile "I" ayrı harfler,
    /// veritabanı harmanlaması da her kurulumda aynı değil.
    /// </summary>
    private static readonly StringComparer TurkishComparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    // — taslak okuma —

    /// <summary>
    /// Akışa girildiğinde açık taslağı getirir, yoksa yenisini açar. Kullanıcının aynı anda
    /// tek taslağı olur. Düzenleme modunda ilan bulunamazsa null döner (404).
    /// </summary>
    public async Task<ListingDraftDto?> GetOrCreateDraftAsync(
        Guid sellerId, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (listingId is not null && draft is null)
        {
            // Düzenleme modunda olmayan ilan için taslak açılmaz.
            return null;
        }

        if (draft is null)
        {
            draft = new Listing
            {
                Title = "",
                Description = "",
                Slug = "taslak",
                City = "",
                District = "",
                SellerId = sellerId,
                Status = ListingStatus.Taslak
            };

            db.Listings.Add(draft);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (IsDuplicateKey(exception))
            {
                // Aynı anda gelen ikinci istek taslağı bizden önce açtı (filtreli benzersiz
                // indeks). Kaybeden taraf yenisini değil, açılanı kullanır.
                db.Entry(draft).State = EntityState.Detached;

                draft = await LoadAsync(sellerId, null, cancellationToken)
                        ?? throw new InvalidOperationException("Taslak açılamadı.");
            }
        }

        return await ToDtoAsync(draft, cancellationToken);
    }

    /// <summary>
    /// Yalnızca açık taslak silinebilir. Yayındaki bir ilan düzenleme akışından yanlışlıkla
    /// kaldırılamaz; sahiplik ve durum birlikte denetlenir. Veritabanındaki ilişkiler cascade
    /// ile silinir, diskteki fotoğraf türevleri de ardından temizlenir.
    /// </summary>
    public async Task<Result> DeleteDraftAsync(
        Guid sellerId, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null || draft.Status != ListingStatus.Taslak)
        {
            return Result.Failure("Silinecek taslak bulunamadı.");
        }

        var storageKeys = draft.Photos.Select(photo => photo.StorageKey).ToList();

        db.Listings.Remove(draft);
        await db.SaveChangesAsync(cancellationToken);

        // Veritabanı kaydı artık yok; tek bir bozuk/erişilemeyen dosya taslağın silinmiş
        // sayılmasını engellemesin. Sonraki temizlik çalışması sahipsiz dosyayı kaldırabilir.
        foreach (var key in storageKeys)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (IOException)
            {
                // En iyi çabayla dosya temizliği.
            }
            catch (UnauthorizedAccessException)
            {
                // En iyi çabayla dosya temizliği.
            }
        }

        return Result.Success();
    }

    // — 2. adım: detaylar —

    /// <summary>
    /// Alanlar boş da gelebilir — taslak her değişiklikte kaydedilir. Zorunluluk denetimi
    /// "Devam et"e basıldığında denetleyicide (model doğrulaması) yapılır.
    /// </summary>
    public async Task<Result> SaveDetailsAsync(
        Guid sellerId,
        string? title,
        Guid? categoryId,
        ListingCondition? condition,
        string? description,
        IReadOnlyDictionary<string, string?> fields,
        Guid? listingId = null,
        CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        // null = alan gönderilmedi (başka adımdan kayıt), "" = kullanıcı sildi.
        // Bu ayrım olmadan 3. adımdaki otomatik kayıt, 2. adımda yazılanları siliyordu.
        if (title is not null)
        {
            draft.Title = title.Trim();

            if (draft.Title.Length > 0)
            {
                draft.Slug = Slug.From(draft.Title);
            }
        }

        if (description is not null)
        {
            draft.Description = description.Trim();
        }

        draft.UpdatedAt = DateTime.UtcNow;

        if (categoryId is { } id)
        {
            draft.CategoryId = id;
        }

        var categorySlug = await CategorySlugAsync(draft.CategoryId, cancellationToken);

        // Kategori değişince önceki dalın tiplenmiş satırı anlamını yitirir; yeni dal
        // aynı kalıyorsa satır <b>korunur</b>. Eskiden iki navigasyon da körlemesine
        // boşaltılıyordu: aynı dalın iki alt kategorisi arasında geçerken (android ↔
        // iphone) satır hem silinmeye hem eklenmeye çalışılıyor, EF de aynı anahtarı iki
        // kez izleyemediği için istisna atıyordu.
        DropDetailsOutsideBranch(draft, categorySlug);

        if (condition is not null)
        {
            // Kategori değişince form eski dalın durum seçeneğini taşımaya devam eder
            // ("Az kullanılmış" telefondan otomobile). Bu bir kullanıcı hatası değil,
            // sayfanın henüz tazelenmemiş olmasıdır: kayıt reddedilirse kategori
            // değişikliği de kaydedilmeden düşüyordu. Uymayan değer yazılmaz, atılır.
            draft.Condition = categorySlug == CategorySlugs.Cars
                && condition is not (ListingCondition.Sifir or ListingCondition.IkinciEl)
                    ? null
                    : condition;
        }

        // Kategoriye özel alanlar yalnızca o formdan geldiğinde yazılır; başka adımdan
        // gelen kayıt bunları sıfırlamaz.
        if (fields.Count > 0)
        {
            var computerCatalog = IsComputerCategory(categorySlug)
                ? await GetComputerCatalogAsync(categorySlug!, cancellationToken)
                : null;
            ApplyCategoryFields(draft, categorySlug, fields, computerCatalog);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            // Aynı taslağa iki kayıt isteği çakıştı (otomatik kayıt + düğme, ya da iki sekme):
            // ikisi de detay satırını (car_details/phone_details) eklemeye çalıştı, biri
            // birincil anahtarı kaptı. İkisi de aynı formu taşıdığı için kaybeden isteğin
            // yazacağı bir şey kalmaz — sıradaki kayıt zaten güncel hâli yazar.
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Aynı çakışmanın öbür yüzü: kaybeden istek, öteki isteğin çoktan sildiği
            // detay satırını silmeye çalışır ve "0 satır etkilendi" alır. Satır zaten
            // gitmiş; istenen sonuç sağlanmış demektir.
            return Result.Success();
        }

        return Result.Success();
    }

    /// <summary>
    /// Seçili dala ait olmayan tiplenmiş detay satırını siler. Silme <b>açıkça</b> yapılır:
    /// navigasyonu null'a çekmek EF'in bağı koparıp satırı öksüz saymasına güveniyordu,
    /// aynı istekte yeni satır da eklenince iki iş tek anahtar üzerinde çakışıyordu.
    /// </summary>
    private void DropDetailsOutsideBranch(Listing draft, string? categorySlug)
    {
        if (draft.Car is { } car && !IsCarCategory(categorySlug))
        {
            db.CarDetails.Remove(car);
            draft.Car = null;
        }

        if (draft.Phone is { } phone && !IsPhoneCategory(categorySlug))
        {
            db.PhoneDetails.Remove(phone);
            draft.Phone = null;
        }
    }

    /// <summary>Birincil anahtar / benzersiz indeks ihlali (SQL Server 2627 ve 2601).</summary>
    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2627 or 2601 };

    // — 3. adım: fiyat ve konum —

    public async Task<Result> SavePricingAsync(
        Guid sellerId,
        decimal? price,
        bool isNegotiable,
        DeliveryOption delivery,
        string? city,
        string? district,
        double? latitude = null,
        double? longitude = null,
        Guid? listingId = null,
        CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        var now = DateTime.UtcNow;
        var priceChanged = false;

        // Değişiklikten önceki fiyat: favorilerdeki rozetin tabanı buna çekilecek.
        var previousPrice = draft.Price;

        // Detaylar adımıyla aynı kural: null = gönderilmedi, "" = silindi.
        if (price is { } value)
        {
            if (draft.Status == ListingStatus.Yayinda && value > 0)
            {
                // Yayındaki ilanda fiyat değişikliği geçmişe yazılır — favorilerdeki
                // "%12 düştü" rozeti bu kayıtlara dayanır.
                priceChanged = value != draft.Price;
                draft.ChangePrice(value, now);
            }
            else
            {
                draft.Price = value;
            }
        }

        if (city is not null)
        {
            draft.City = city.Trim();
        }

        if (district is not null)
        {
            draft.District = district.Trim();
        }

        // Konum resmî listeye uymalı: alanlar metin olarak saklandığı için tek koruma bu.
        // Boş bırakmak serbest (ara kayıt eksik veri kabul eder), uydurmak değil.
        if (!await IsKnownLocationAsync(draft.City, draft.District, cancellationToken))
        {
            return Result.Failure("Seçtiğin il/ilçe listede yok. Listeden seçer misin?");
        }

        draft.IsNegotiable = isNegotiable;
        draft.Delivery = delivery;
        draft.UpdatedAt = now;

        if (latitude is { } lat && longitude is { } lon)
        {
            draft.Location = Geo.CreatePoint(lon, lat);
        }

        await db.SaveChangesAsync(cancellationToken);

        if (priceChanged)
        {
            // İlanı favorileyenler değişimi favorilerinde görsün.
            await favorites.MarkPriceChangedAsync(draft.Id, previousPrice, now, cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>
    /// Taslağı yayına alır; düzenleme modunda yayındaki ilanın değişikliklerini onaylar.
    /// Eksik alan varsa hepsi birden döner — kullanıcı hangi adıma döneceğini görsün.
    /// </summary>
    public async Task<Result<PublishedListing>> PublishAsync(
        Guid sellerId, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result<PublishedListing>.Failure("Yayınlanacak taslak bulunamadı.");
        }

        var missing = new List<string>();

        if (draft.Photos.Count == 0)
        {
            missing.Add("En az bir fotoğraf ekle.");
        }

        if (string.IsNullOrWhiteSpace(draft.Title))
        {
            missing.Add("İlanına bir başlık yaz.");
        }

        if (draft.CategoryId is null)
        {
            missing.Add("Bir kategori seç.");
        }

        if (string.IsNullOrWhiteSpace(draft.Description))
        {
            missing.Add("Ürünü birkaç cümleyle anlat.");
        }

        if (draft.Price <= 0)
        {
            missing.Add("Bir fiyat yaz.");
        }

        if (string.IsNullOrWhiteSpace(draft.City) || string.IsNullOrWhiteSpace(draft.District))
        {
            missing.Add("Konumunu seç.");
        }

        if (missing.Count > 0)
        {
            return Result<PublishedListing>.Failure([.. missing]);
        }

        if (await QuotaBlockAsync(sellerId, draft, cancellationToken) is { } blocked)
        {
            return Result<PublishedListing>.Failure(
                $"{blocked.CategoryName} dalında {blocked.Limit} ilan hakkın var ve " +
                $"{blocked.Published} tanesini kullandın. Devam etmek için ek ilan hakkı alman gerekiyor.");
        }

        var now = DateTime.UtcNow;

        // Satılmış ilan da düzenlenebilir ama kaydetmek onu yayına döndürmez —
        // tekrar satışa çıkarmak ayrı bir karardır. Taslak ve süresi dolmuş yayına girer.
        var goesLive = draft.Status is ListingStatus.Taslak or ListingStatus.SuresiDoldu;

        draft.UpdatedAt = now;
        draft.Slug = Slug.From(draft.Title);

        if (goesLive)
        {
            draft.Status = ListingStatus.Yayinda;
            draft.PublishedAt = now;
            draft.ExpiresAt = now + Lifetime;

            // Fiyat geçmişinin ilk kaydı yayın anında düşülür — düşüş rozeti buna dayanır.
            // Düzenlemede eklenmez; fiyat değişikliğini ChangePrice zaten kaydeder.
            draft.PriceHistory.Add(new PriceHistory
            {
                ListingId = draft.Id,
                Price = draft.Price,
                ChangedAt = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        return Result<PublishedListing>.Success(new PublishedListing(draft.Id, draft.Slug));
    }

    /// <summary>
    /// Taslağın dalında yayın kotası dolduysa o dalın kota özetini döner, aksi hâlde null.
    /// Fiyat adımı yayın reddedildiğinde bunu okur — kullanıcıyı ek ilan hakkı ekranına
    /// yönlendirebilmek için hangi dalın dolduğunu bilmesi gerekiyor.
    /// </summary>
    public async Task<CategoryQuotaDto?> GetQuotaBlockAsync(
        Guid sellerId, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        return draft is null ? null : await QuotaBlockAsync(sellerId, draft, cancellationToken);
    }

    /// <summary>
    /// Kategori başına <see cref="ListingAllowance.FreeQuota"/> ücretsiz ilan; fazlası satın
    /// alınmış ek hak ister. Yayındaki ilan yeniden kaydedilirken kota tekrar denetlenmez —
    /// zaten sayılıyor.
    /// </summary>
    private async Task<CategoryQuotaDto?> QuotaBlockAsync(
        Guid sellerId, Listing draft, CancellationToken cancellationToken)
    {
        if (draft.Status == ListingStatus.Yayinda || draft.CategoryId is null)
        {
            return null;
        }

        var slug = await db.Categories
            .Where(c => c.Id == draft.CategoryId)
            .Select(c => c.Slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (slug is null)
        {
            return null;
        }

        // Kota dal düzeyinde tutulur: "vasita/otomobil" → "vasita".
        var root = CheckoutService.RootOf(slug);
        var quota = await checkout.CanPublishAsync(sellerId, root, cancellationToken);

        if (quota.Allowed)
        {
            return null;
        }

        var name = await db.Categories
            .Where(c => c.Slug == root)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken);

        return new CategoryQuotaDto(
            name ?? root, root, quota.Published, quota.Limit, false, quota.NextExpiry);
    }

    // — 1. adım: fotoğraflar —

    /// <summary>İlk fotoğraf kapaktır.</summary>
    public async Task<Result<DraftPhotoDto>> AddPhotoAsync(
        Guid sellerId, Stream content, string fileName, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result<DraftPhotoDto>.Failure("İlan bulunamadı.");
        }

        if (draft.Photos.Count >= MaxPhotos)
        {
            return Result<DraftPhotoDto>.Failure($"En fazla {MaxPhotos} fotoğraf ekleyebilirsin.");
        }

        StoredImage stored;

        try
        {
            stored = await storage.SaveAsync(content, fileName, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return Result<DraftPhotoDto>.Failure("Fotoğraf yükleme işlemi iptal edildi. Tekrar dener misin?");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Result<DraftPhotoDto>.Failure("Bu dosyayı okuyamadık. JPEG, PNG veya WebP dener misin?");
        }

        var photo = new ListingPhoto
        {
            ListingId = draft.Id,
            StorageKey = stored.StorageKey,
            Width = stored.Width,
            Height = stored.Height,
            Order = draft.Photos.Count == 0 ? 0 : draft.Photos.Max(p => p.Order) + 1
        };

        draft.Photos.Add(photo);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Dosya yazıldıktan sonra tarayıcı isteği keserse dosya/veritabanı birbirinden kopmasın.
            draft.Photos.Remove(photo);
            db.Entry(photo).State = EntityState.Detached;
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            return Result<DraftPhotoDto>.Failure("Fotoğraf yükleme işlemi iptal edildi. Tekrar dener misin?");
        }
        catch
        {
            draft.Photos.Remove(photo);
            db.Entry(photo).State = EntityState.Detached;
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }

        return Result<DraftPhotoDto>.Success(new DraftPhotoDto(
            photo.Id,
            storage.GetUrl(photo.StorageKey, ImageSize.Thumb),
            storage.GetUrl(photo.StorageKey, ImageSize.Card),
            photo.Order));
    }

    public async Task<Result> RemovePhotoAsync(
        Guid sellerId, Guid photoId, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);
        var photo = draft?.Photos.FirstOrDefault(p => p.Id == photoId);

        if (draft is null || photo is null)
        {
            return Result.Failure("Fotoğraf bulunamadı.");
        }

        draft.Photos.Remove(photo);
        db.ListingPhotos.Remove(photo);

        // Silinenin ardından sıra numaraları boşluksuz kalsın — kapak hep 0.
        var order = 0;

        foreach (var remaining in draft.Photos.OrderBy(p => p.Order))
        {
            remaining.Order = order++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync(photo.StorageKey, cancellationToken);

        return Result.Success();
    }

    /// <summary>Sürükle-bırak sonrası yeni sıra. Listedeki ilk kimlik kapak olur.</summary>
    public async Task<Result> ReorderPhotosAsync(
        Guid sellerId, IReadOnlyList<Guid> photoIds, Guid? listingId = null, CancellationToken cancellationToken = default)
    {
        var draft = await LoadAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        var order = 0;

        foreach (var id in photoIds)
        {
            var photo = draft.Photos.FirstOrDefault(p => p.Id == id);

            if (photo is not null)
            {
                photo.Order = order++;
            }
        }

        // İstekte yer almayan fotoğraflar sona alınır.
        foreach (var photo in draft.Photos.Where(p => !photoIds.Contains(p.Id)).OrderBy(p => p.Order))
        {
            photo.Order = order++;
        }

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // — form yardımcıları —

    /// <summary>
    /// Projeye gömülü araç kataloğu. CSV bir kez okunur; marka → seri → model hiyerarşisi
    /// bütün isteklerde değişmeden paylaşılır.
    /// </summary>
    public CarCatalogDto GetCarCatalog() => CarCatalog.Value;

    /// <summary>
    /// Arama filtresinin de ilan formuyla aynı marka/seri/model/paket sözlüğünü kullanmasını sağlar.
    /// Katalog değişmez ve <see cref="Lazy{T}"/> ile uygulama başına yalnızca bir kez okunur.
    /// </summary>
    public static CarCatalogDto SharedCarCatalog => CarCatalog.Value;

    private static CarCatalogDto LoadCarCatalog()
    {
        using var stream = ReadCatalog("otomobil.json");

        var rows = JsonSerializer.Deserialize<List<CarCatalogRow>>(stream)
            ?.Where(row => !string.IsNullOrWhiteSpace(row.Brand)
                && !string.IsNullOrWhiteSpace(row.Series)
                && !string.IsNullOrWhiteSpace(row.Model)
                && !string.IsNullOrWhiteSpace(row.Trim))
            .ToList() ?? [];

        var comparer = TurkishComparer;
        var brandGroups = rows.GroupBy(row => row.Brand, comparer).OrderBy(group => group.Key, comparer).ToList();

        var seriesByBrand = brandGroups.ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<string>)group.Select(row => row.Series)
                .Distinct(comparer).OrderBy(value => value, comparer).ToList(),
            comparer);

        var modelsByBrandAndSeries = brandGroups.ToDictionary(
            brand => brand.Key,
            brand => (IReadOnlyDictionary<string, IReadOnlyList<string>>)brand
                .GroupBy(row => row.Series, comparer)
                .ToDictionary(
                    series => series.Key,
                    series => (IReadOnlyList<string>)series.Select(row => row.Model)
                        .Distinct(comparer).OrderBy(value => value, comparer).ToList(),
                    comparer),
            comparer);

        var trimsByBrandSeriesAndModel = rows
            .GroupBy(row => row.Brand, comparer)
            .ToDictionary(
                brand => brand.Key,
                brand => (IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>)brand
                    .GroupBy(row => row.Series, comparer)
                    .ToDictionary(
                        series => series.Key,
                        series => (IReadOnlyDictionary<string, IReadOnlyList<string>>)series
                            .GroupBy(row => row.Model, comparer)
                            .ToDictionary(
                                model => model.Key,
                                model => (IReadOnlyList<string>)model.Select(row => row.Trim)
                                    .Distinct(comparer).OrderBy(value => value, comparer).ToList(),
                                comparer),
                        comparer),
                comparer);

        return new CarCatalogDto(
            brandGroups.Select(group => group.Key).ToList(),
            seriesByBrand,
            modelsByBrandAndSeries,
            trimsByBrandSeriesAndModel);
    }

    private sealed record CarCatalogRow(
        [property: JsonPropertyName("marka")] string Brand,
        [property: JsonPropertyName("seri")] string Series,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("paket")] string Trim);

    /// <summary>
    /// Projeye gömülü telefon kataloğu (<c>Data/Catalog/telefon.json</c>). Otomobilde olduğu
    /// gibi dosya bir kez okunur ve bütün isteklerde paylaşılır.
    ///
    /// Araç kataloğundan farkı: telefonun listeleri dosyayla <b>bitmiyor</b>, veritabanındaki
    /// gerçek ilanlardan gelen marka/model de üstüne ekleniyor
    /// (bkz. <see cref="GetPhoneCatalogAsync"/>) — dosya taban, veri ise ek.
    /// </summary>
    private static PhoneSeedCatalog LoadPhoneSeed()
    {
        using var stream = ReadCatalog("telefon.json");

        var seed = JsonSerializer.Deserialize<PhoneSeedFile>(stream)
            ?? throw new InvalidOperationException("Telefon kataloğu okunamadı.");

        var comparer = TurkishComparer;

        var models = seed.Brands
            .Where(brand => Listed(brand.Name))
            .GroupBy(brand => brand.Name, comparer)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .SelectMany(brand => brand.Models)
                    .Where(Listed)
                    .Distinct(comparer)
                    .OrderBy(model => model, comparer)
                    .ToList(),
                comparer);

        return new PhoneSeedCatalog(
            models,
            [.. seed.Colors.Where(Listed).Distinct(comparer).OrderBy(color => color, comparer)],
            [.. seed.Storages.Distinct().Order()]);
    }

    /// <summary>Gömülü katalog dosyasını açar; adı sabit, içerik dağıtımla gelir.</summary>
    private static Stream ReadCatalog(string fileName)
    {
        var assembly = typeof(DraftService).Assembly;

        var resourceName = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Katalog kaynağı bulunamadı: {fileName}");

        return assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Katalog kaynağı açılamadı: {fileName}");
    }

    /// <summary>Dosyadan okunan taban katalog; veritabanı değerleriyle birleştirilir.</summary>
    private sealed record PhoneSeedCatalog(
        IReadOnlyDictionary<string, IReadOnlyList<string>> ModelsByBrand,
        IReadOnlyList<string> Colors,
        IReadOnlyList<int> Storages);

    private sealed record PhoneSeedFile(
        [property: JsonPropertyName("markalar")] IReadOnlyList<PhoneSeedBrand> Brands,
        [property: JsonPropertyName("renkler")] IReadOnlyList<string> Colors,
        [property: JsonPropertyName("depolamalar")] IReadOnlyList<int> Storages);

    private sealed record PhoneSeedBrand(
        [property: JsonPropertyName("marka")] string Name,
        [property: JsonPropertyName("modeller")] IReadOnlyList<string> Models);

    /// <summary>
    /// Telefon alanlarının açılır liste kaynağı: marka, model, renk ve depolama değerleri.
    /// Listede olmayan ürünler için her alanda "Diğer" vardır, o yüzden veride geçen "Diğer"
    /// kaydı listeye ayrıca konmaz.
    ///
    /// İki kaynak birleşir: <b>taban</b> gömülü katalog dosyasıdır (otomobildeki gibi), üstüne
    /// veritabanındaki gerçek ilanların marka/model/renk/depolama değerleri eklenir. Yalnızca
    /// dosya olsaydı içe aktarılan ya da "Diğer" ile yazılmış gerçek ürünler listeden düşer,
    /// yalnızca veritabanı olsaydı boş kurulumda hiçbir seçenek çıkmazdı.
    ///
    /// Aynı istek içinde hem alan tanımları hem sayfaya gömülen model eşlemesi bunu okur —
    /// sonuç servis örneğinde tutulur (servis istek kapsamlıdır).
    /// </summary>
    public async Task<PhoneCatalogDto> GetPhoneCatalogAsync(CancellationToken cancellationToken = default)
    {
        if (phoneCatalog is not null)
        {
            return phoneCatalog;
        }

        if (cache.TryGetValue(PhoneCatalogCacheKey, out PhoneCatalogDto? cached) && cached is not null)
        {
            return phoneCatalog = cached;
        }

        // Yalnızca gerçek ürünler listeye girer: taslaklar (ve reddedilenler) sayılsaydı
        // herkesin yazdığı her değer bir sonrakinin açılır listesine düşerdi.
        var catalogued = db.PhoneDetails
            .AsNoTracking()
            .Where(p => p.Listing!.Status != ListingStatus.Taslak
                        && p.Listing.Status != ListingStatus.Reddedildi);

        var pairs = await catalogued
            .Select(p => new { p.Brand, p.Model })
            .Distinct()
            .ToListAsync(cancellationToken);

        var colors = await catalogued
            .Select(p => p.Color)
            .Distinct()
            .ToListAsync(cancellationToken);

        var storages = await catalogued
            .Where(p => p.StorageGb != null)
            .Select(p => p.StorageGb!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Sıralama Türkçe harmanlamayla veritabanında değil burada yapılır (il/ilçe ile aynı).
        var comparer = TurkishComparer;
        var seed = PhoneSeed.Value;

        // Dosyadan gelen taban kopyalanır: Lazy'nin tuttuğu sözlük her istekte aynı örnektir,
        // veritabanı değerleri doğrudan onun üstüne yazılamaz.
        var models = seed.ModelsByBrand.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.ToList(),
            comparer);

        foreach (var pair in pairs.Where(p => Listed(p.Brand) && Listed(p.Model)))
        {
            if (!models.TryGetValue(pair.Brand, out var brandModels))
            {
                brandModels = [];
                models[pair.Brand] = brandModels;
            }

            if (!brandModels.Contains(pair.Model, comparer))
            {
                brandModels.Add(pair.Model);
            }
        }

        phoneCatalog = new PhoneCatalogDto(
            models.Keys.Order(comparer).ToList(),
            models.ToDictionary(
                entry => entry.Key,
                entry => (IReadOnlyList<string>)entry.Value.Order(comparer).ToList(),
                comparer),
            seed.Colors.Concat(colors.Where(Listed)).Distinct(comparer).Order(comparer).ToList(),
            seed.Storages.Concat(storages).Distinct().Order().ToList());

        return cache.Set(PhoneCatalogCacheKey, phoneCatalog, CatalogLifetime);
    }

    /// <summary>
    /// Seçilen bilgisayar dalındaki gerçek ilanlardan form seçeneklerini üretir. Arama
    /// filtresi de aynı <see cref="ComputerDetail"/> sütunlarını okuduğu için burada seçilen
    /// değer yayınlandıktan sonra doğrudan filtrelenebilir.
    /// </summary>
    public async Task<ComputerCatalogDto> GetComputerCatalogAsync(
        string categorySlug, CancellationToken cancellationToken = default)
    {
        var cacheKey = ComputerCatalogCachePrefix + categorySlug;
        if (cache.TryGetValue(cacheKey, out ComputerCatalogDto? cached) && cached is not null)
        {
            return cached;
        }

        var rows = await db.ComputerDetails
            .AsNoTracking()
            .Where(detail => detail.Listing != null
                             && detail.Listing.Status != ListingStatus.Taslak
                             && detail.Listing.Status != ListingStatus.Reddedildi
                             && detail.Listing.Category != null
                             && (detail.Listing.Category.Slug == categorySlug
                                 || detail.Listing.Category.Slug.StartsWith(categorySlug + "/")))
            .Select(detail => new
            {
                detail.Brand,
                detail.RamGb,
                detail.ScreenInches,
                detail.PartType,
                detail.PartTypeLabel
            })
            .ToListAsync(cancellationToken);

        var brands = rows
            .Select(row => row.Brand)
            .Where(Listed)
            .Distinct(TurkishComparer)
            .Order(TurkishComparer)
            .ToList();

        var partTypes = rows
            .Where(row => !string.IsNullOrWhiteSpace(row.PartType))
            .GroupBy(row => row.PartType!, StringComparer.OrdinalIgnoreCase)
            .Select(group => new DraftFieldOption(
                group.Key,
                group.GroupBy(row => row.PartTypeLabel, TurkishComparer)
                    .OrderByDescending(labels => labels.Count())
                    .Select(labels => labels.Key)
                    .FirstOrDefault(label => !string.IsNullOrWhiteSpace(label)) ?? group.Key))
            .OrderBy(option => option.Label, TurkishComparer)
            .ToList();

        var catalog = new ComputerCatalogDto(
            brands,
            rows.Where(row => row.RamGb is > 0)
                .Select(row => row.RamGb!.Value)
                .Distinct()
                .Order()
                .ToList(),
            rows.Where(row => row.ScreenInches is > 0)
                .Select(row => row.ScreenInches!.Value)
                .Distinct()
                .Order()
                .ToList(),
            partTypes);

        return cache.Set(cacheKey, catalog, CatalogLifetime);
    }

    /// <inheritdoc cref="LocationService.IsKnownAsync"/>
    private Task<bool> IsKnownLocationAsync(
        string city, string district, CancellationToken cancellationToken) =>
        locations.IsKnownAsync(city, district, cancellationToken);

    /// <summary>Boş ve "Diğer" değerler listeye girmez; "Diğer"i seçici zaten kendisi ekler.</summary>
    private static bool Listed(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && !string.Equals(value, "Diğer", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(value, "Diger", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc cref="LocationService.GetProvincesAsync"/>
    public Task<IReadOnlyList<ProvinceDto>> GetLocationsAsync(CancellationToken cancellationToken = default) =>
        locations.GetProvincesAsync(cancellationToken);

    /// <summary>
    /// Öneri servisi de akışın üzerinde çalıştığı ilanı görmeli; yükleyici tek yerde kalsın
    /// diye buradan açılır (bkz. <see cref="SuggestionService"/>).
    /// </summary>
    public Task<Listing?> FindDraftAsync(
        Guid sellerId, Guid? listingId, CancellationToken cancellationToken = default) =>
        LoadAsync(sellerId, listingId, cancellationToken);

    // — iç yardımcılar —

    /// <summary>
    /// Akışın hedef ilanını ilişkileriyle birlikte yükler — üç adım da aynı sorguyu kullanır.
    /// Kimlik verilmezse satıcının açık taslağı; verilirse o ilan (düzenleme modu).
    /// </summary>
    private Task<Listing?> LoadAsync(Guid sellerId, Guid? listingId, CancellationToken cancellationToken)
    {
        var listings = db.Listings
            .Include(l => l.Photos)
            .Include(l => l.Car)
            .Include(l => l.Phone)
            .Include(l => l.Computer)
            .Include(l => l.Attributes)
            .Where(l => l.SellerId == sellerId);

        return listingId is { } id
            ? listings.FirstOrDefaultAsync(l => l.Id == id, cancellationToken)
            : listings
                .Where(l => l.Status == ListingStatus.Taslak)
                .OrderByDescending(l => l.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>Taslağı ekranın beklediği biçime çevirir; kategori alanları buradan gelir.</summary>
    private async Task<ListingDraftDto> ToDtoAsync(Listing draft, CancellationToken cancellationToken)
    {
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);

        var path = new List<CategoryCrumb>();
        var current = draft.CategoryId is { } categoryId ? categories.GetValueOrDefault(categoryId) : null;
        var categoryName = current?.Name;

        while (current is not null)
        {
            path.Insert(0, new CategoryCrumb(current.Name, current.Slug));
            current = current.ParentId is { } parentId ? categories.GetValueOrDefault(parentId) : null;
        }

        var photos = draft.Photos
            .OrderBy(p => p.Order)
            .Select(p => new DraftPhotoDto(
                p.Id,
                storage.GetUrl(p.StorageKey, ImageSize.Thumb),
                storage.GetUrl(p.StorageKey, ImageSize.Card),
                p.Order))
            .ToList();

        var selectedSlug = path.LastOrDefault()?.Slug;

        return new ListingDraftDto(
            draft.Id,
            NullIfEmpty(draft.Title),
            NullIfEmpty(draft.Description),
            draft.CategoryId,
            categoryName,
            path,
            draft.Condition,
            draft.Price,
            draft.IsNegotiable,
            draft.Delivery,
            NullIfEmpty(draft.City),
            NullIfEmpty(draft.District),
            photos,
            CategoryFieldsFor(
                selectedSlug,
                draft,
                IsPhoneCategory(selectedSlug)
                    ? await GetPhoneCatalogAsync(cancellationToken)
                    : null,
                selectedSlug == CategorySlugs.Cars ? GetCarCatalog() : null,
                IsComputerCategory(selectedSlug)
                    ? await GetComputerCatalogAsync(selectedSlug!, cancellationToken)
                    : null));
    }

    private async Task<string?> CategorySlugAsync(Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is null)
        {
            return null;
        }

        var slug = await db.Categories
            .Where(c => c.Id == categoryId)
            .Select(c => c.Slug)
            .FirstOrDefaultAsync(cancellationToken);

        return slug;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    // — kategoriye özel alanlar —

    /// <summary>
    /// Kategoriye özel form alanlarının tek tanım yeri (2. adım). Otomobil, telefon ve
    /// bilgisayar dalları tiplenmiş alan alır; diğerleri serbest alan torbasını kullanır.
    /// </summary>
    private static IReadOnlyList<DraftFieldDto> CategoryFieldsFor(
        string? selectedSlug, Listing draft,
        PhoneCatalogDto? phoneCatalog, CarCatalogDto? carCatalog,
        ComputerCatalogDto? computerCatalog)
    {
        if (IsCarCategory(selectedSlug) && carCatalog is not null)
        {
            return CarFields(draft.Car, carCatalog);
        }

        if (IsPhoneCategory(selectedSlug) && phoneCatalog is not null)
        {
            return PhoneFields(draft.Phone, phoneCatalog);
        }

        return IsComputerCategory(selectedSlug) && computerCatalog is not null
            ? ComputerFields(selectedSlug!, draft.Computer, computerCatalog)
            : [];
    }

    private static bool IsCarCategory(string? slug) =>
        slug == CategorySlugs.Cars
        || slug?.StartsWith(CategorySlugs.Cars + "/", StringComparison.Ordinal) == true;

    private static bool IsPhoneCategory(string? slug) =>
        slug == CategorySlugs.Phones
        || slug?.StartsWith(CategorySlugs.Phones + "/", StringComparison.Ordinal) == true;

    private static bool IsComputerCategory(string? slug) =>
        slug == CategorySlugs.Computers
        || slug?.StartsWith(CategorySlugs.Computers + "/", StringComparison.Ordinal) == true;

    private static List<DraftFieldDto> CarFields(CarDetail? car, CarCatalogDto catalog) =>
    [
        Choice("car.brand", "Marka", car?.Brand, catalog.Brands, required: true),
        Choice("car.series", "Seri", car?.Series, catalog.SeriesFor(car?.Brand), required: true),
        Choice("car.model", "Model", car?.Model, catalog.ModelsFor(car?.Brand, car?.Series), required: true),
        Choice(
            "car.trim", "Donanım paketi", car?.Trim,
            catalog.TrimsFor(car?.Brand, car?.Series, car?.Model),
            required: catalog.TrimsFor(car?.Brand, car?.Series, car?.Model).Count > 0),
        Number("car.year", "Model yılı", car?.ModelYear, required: true, placeholder: "2018"),
        Number("car.km", "Kilometre", car?.Km, required: true, suffix: "km"),
        Select(
            "car.fuel", "Yakıt",
            car is { Fuel: FuelType.Benzin, HasLpg: true } ? "BenzinLpg" : car?.Fuel.ToString(),
        [
            new DraftFieldOption(nameof(FuelType.Benzin), "Benzin"),
            new DraftFieldOption("BenzinLpg", "Benzin & LPG"),
            new DraftFieldOption(nameof(FuelType.Dizel), "Dizel"),
            new DraftFieldOption(nameof(FuelType.Elektrik), "Elektrik"),
            new DraftFieldOption(nameof(FuelType.Hibrit), "Hibrit")
        ], required: true),
        Select("car.transmission", "Vites", car?.Transmission.ToString(), EnumOptions<TransmissionType>(), required: true),
        Select("car.drivetrain", "Çekiş", car?.Drivetrain.ToString(),
        [
            new DraftFieldOption(nameof(DrivetrainType.OndenCekis), "Önden çekiş"),
            new DraftFieldOption(nameof(DrivetrainType.ArkadanItis), "Arkadan itiş"),
            new DraftFieldOption(nameof(DrivetrainType.DortCeker), "4 çeker"),
            new DraftFieldOption(nameof(DrivetrainType.Diger), "Diğer")
        ]),
        Text("car.body", "Kasa tipi", car?.BodyType, required: true, placeholder: "Örn. Sedan"),
        Text("car.color", "Renk", car?.Color, required: true, placeholder: "Örn. Beyaz"),
        YesNo("car.heavyDamage", "Ağır hasar kayıtlı", car?.HasHeavyDamageRecord == true),
        YesNo("car.tradein", "Takas", car?.AcceptsTradeIn == true),
        .. CarPanelFields(car)
    ];

    private static readonly (string Key, string Label)[] CarPanels =
    [
        ("frontBumper", "Ön tampon"),
        ("hood", "Motor kaputu"),
        ("roof", "Tavan"),
        ("rearBumper", "Arka tampon"),
        ("trunk", "Bagaj kapağı"),
        ("leftFrontFender", "Sol ön çamurluk"),
        ("leftFrontDoor", "Sol ön kapı"),
        ("leftRearDoor", "Sol arka kapı"),
        ("leftRearFender", "Sol arka çamurluk"),
        ("rightFrontFender", "Sağ ön çamurluk"),
        ("rightFrontDoor", "Sağ ön kapı"),
        ("rightRearDoor", "Sağ arka kapı"),
        ("rightRearFender", "Sağ arka çamurluk")
    ];

    private static readonly DraftFieldOption[] CarPanelOptions =
    [
        new(nameof(CarPanelCondition.Original), "Orijinal"),
        new(nameof(CarPanelCondition.LocallyPainted), "Lokal boyalı"),
        new(nameof(CarPanelCondition.Painted), "Boyalı"),
        new(nameof(CarPanelCondition.Replaced), "Değişen")
    ];

    private static IEnumerable<DraftFieldDto> CarPanelFields(CarDetail? car)
    {
        Dictionary<string, CarPanelCondition> saved = [];
        if (!string.IsNullOrWhiteSpace(car?.PanelConditionsJson))
        {
            try
            {
                saved = JsonSerializer.Deserialize<Dictionary<string, CarPanelCondition>>(
                    car.PanelConditionsJson) ?? [];
            }
            catch (JsonException)
            {
                // Eski veya elle değiştirilmiş kayıt formun geri kalanını bozmamalı.
            }
        }

        foreach (var (key, label) in CarPanels)
        {
            var value = saved.TryGetValue(key, out var condition) ? condition.ToString() : null;
            yield return new DraftFieldDto(
                $"car.panel.{key}", label, value, DraftFieldKind.CarPanel, true, CarPanelOptions);
        }
    }

    /// <summary>
    /// Marka, model, renk ve depolama katalogdan gelen açılır listelerdir; listede olmayan
    /// ürün için hepsinde "Diğer" vardır. Model listesi seçili markaya göre daralır —
    /// marka değişince tarayıcı listeyi gömülü eşlemeden yeniden kurar.
    /// </summary>
    private static List<DraftFieldDto> PhoneFields(PhoneDetail? phone, PhoneCatalogDto catalog) =>
    [
        Choice("phone.brand", "Marka", phone?.Brand, catalog.Brands, required: true),
        Choice("phone.model", "Model", phone?.Model, catalog.ModelsFor(phone?.Brand), required: true),
        Choice("phone.color", "Renk", phone?.Color, catalog.Colors, required: true),
        // Birim seçeneklerin kendisinde ("128 GB", "1 TB") — etikete ayrıca yazılmaz.
        Choice(
            "phone.storage",
            "Depolama",
            phone?.StorageGb?.ToString(Invariant),
            catalog.Storages.Select(gb => new DraftFieldOption(gb.ToString(Invariant), Turkish.Storage(gb))).ToList()),
        Number("phone.battery", "Batarya sağlığı", phone?.BatteryPctLow, suffix: "%", placeholder: "89"),
        Select("phone.warranty", "Garanti", phone?.Warranty.ToString(),
        [
            new DraftFieldOption(nameof(PhoneWarrantyType.Yok), "Garantisiz"),
            new DraftFieldOption(nameof(PhoneWarrantyType.Distributor), "Distribütör garantili"),
            new DraftFieldOption(nameof(PhoneWarrantyType.Ithalatci), "İthalatçı garantili")
        ]),
        // Diğer alanlar gibi açılır liste. İşaret kutusu üç durumu anlatamıyordu: işaretsiz
        // kutu "5G yok" mu, "bilmiyorum" mu belli değildi ve kayda hep "bilinmiyor" düşüyordu.
        YesNoOptional("phone.5g", "5G", phone?.Has5g)
    ];

    private static IReadOnlyList<DraftFieldDto> ComputerFields(
        string categorySlug, ComputerDetail? computer, ComputerCatalogDto catalog)
    {
        var warranty = Select(
            "computer.warranty", "Garanti",
            computer?.HasWarranty switch { true => "true", false => "false", _ => null },
        [
            new DraftFieldOption("true", "Var"),
            new DraftFieldOption("false", "Yok")
        ], required: true);

        if (categorySlug == CategorySlugs.ComputerComponents)
        {
            return
            [
                Select(
                    "computer.type", "Tür", computer?.PartType,
                    catalog.PartTypes, required: true),
                Choice("computer.brand", "Marka", computer?.Brand, catalog.Brands, required: true),
                warranty
            ];
        }

        if (categorySlug is not (CategorySlugs.DesktopComputers or CategorySlugs.LaptopComputers))
        {
            return [];
        }

        var ramOptions = catalog.RamOptions
            .Select(size => new DraftFieldOption(size.ToString(Invariant), $"{size} GB"))
            .ToList();
        var screenOptions = catalog.ScreenOptions
            .Select(size => new DraftFieldOption(
                size.ToString("0.#", Invariant),
                $"{size.ToString("0.#", CultureInfo.GetCultureInfo("tr-TR"))} inç"))
            .ToList();

        return
        [
            Choice("computer.brand", "Marka", computer?.Brand, catalog.Brands, required: true),
            Choice(
                "computer.ram", "RAM (Sistem Belleği)", computer?.RamGb?.ToString(Invariant),
                ramOptions, required: true),
            Choice(
                "computer.screen", "Ekran Boyutu", computer?.ScreenInches?.ToString("0.#", Invariant),
                screenOptions, required: true),
            warranty
        ];
    }

    private static IReadOnlyList<DraftFieldOption> EnumOptions<TEnum>() where TEnum : struct, Enum =>
        Enum.GetNames<TEnum>().Select(name => new DraftFieldOption(name, name)).ToList();

    private static DraftFieldDto Text(string name, string label, string? value, bool required = false, string? placeholder = null) =>
        new(name, label, value, DraftFieldKind.Text, required, [], placeholder);

    private static DraftFieldDto Number(string name, string label, int? value, bool required = false, string? suffix = null, string? placeholder = null) =>
        new(name, label, value?.ToString(Invariant), DraftFieldKind.Number, required, [], placeholder, suffix);

    private static DraftFieldDto Select(string name, string label, string? value, IReadOnlyList<DraftFieldOption> options, bool required = false) =>
        new(name, label, value, DraftFieldKind.Select, required, options);

    /// <summary>Katalogdan beslenen açılır liste; sonunda "Diğer" ve serbest metin kutusu.</summary>
    private static DraftFieldDto Choice(
        string name, string label, string? value, IReadOnlyList<string> values,
        bool required = false, string? suffix = null) =>
        Choice(
            name, label, value,
            values.Select(item => new DraftFieldOption(item, item)).ToList(),
            required, suffix);

    private static DraftFieldDto Choice(
        string name, string label, string? value, IReadOnlyList<DraftFieldOption> options,
        bool required = false, string? suffix = null) =>
        new(name, label, value, DraftFieldKind.Select, required, options, Suffix: suffix, AllowsOther: true);

    // Checkbox yardımcısı kaldırıldı: tek kullanıcısı 5G idi, o da açılır listeye geçti.
    // DraftFieldKind.Checkbox ve görünümdeki karşılığı duruyor — sonraki iki durumlu alan
    // için altyapı hazır.

    private static DraftFieldDto YesNo(string name, string label, bool value) =>
        Select(name, label, value ? "true" : "false",
        [
            new DraftFieldOption("true", "Evet"),
            new DraftFieldOption("false", "Hayır")
        ], required: true);

    /// <summary>
    /// Üç durumlu var/yok: boş bırakılabilir. Bilinmeyen bir özelliği "Yok" diye kaydetmek
    /// yanlış bilgi olurdu — künyede bu satır yalnızca cevaplanmışken görünüyor.
    /// </summary>
    private static DraftFieldDto YesNoOptional(string name, string label, bool? value) =>
        Select(name, label, value switch { true => "true", false => "false", _ => null },
        [
            new DraftFieldOption("true", "Var"),
            new DraftFieldOption("false", "Yok")
        ]);

    private static void ApplyCategoryFields(
        Listing draft,
        string? categorySlug,
        IReadOnlyDictionary<string, string?> fields,
        ComputerCatalogDto? computerCatalog)
    {
        string? Value(string key) => fields.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

        bool Bool(string key) => bool.TryParse(Value(key), out var parsed) && parsed;

        /// <summary>Boş bırakılabilen var/yok: cevap verilmemişse null kalır.</summary>
        bool? OptionalBool(string key) => bool.TryParse(Value(key), out var parsed) ? parsed : null;

        // Açılır listede "Diğer" seçiliyse gerçek değer yanındaki metin kutusundadır.
        string? Chosen(string key) =>
            Value(key) == DraftFields.Other ? Value(DraftFields.OtherFieldName(key)) : Value(key);

        int? Int(string key) => int.TryParse(Chosen(key), NumberStyles.Integer, Invariant, out var parsed)
            ? parsed
            : null;

        decimal? Decimal(string key) => decimal.TryParse(
            Chosen(key), NumberStyles.Number, Invariant, out var parsed)
                ? parsed
                : null;

        TEnum? Parsed<TEnum>(string key) where TEnum : struct, Enum =>
            Enum.TryParse<TEnum>(Value(key), out var parsed) ? parsed : null;

        if (IsCarCategory(categorySlug))
        {
            draft.Car ??= new CarDetail
            {
                ListingId = draft.Id, Brand = "", BrandKey = "", Model = "", BodyType = "", Color = ""
            };

            draft.Car.Brand = Chosen("car.brand") ?? "";
            draft.Car.BrandKey = (Chosen("car.brand") ?? "").ToUpperInvariant();
            draft.Car.Series = Chosen("car.series");
            draft.Car.Model = Chosen("car.model") ?? "";
            draft.Car.Trim = Chosen("car.trim");
            draft.Car.ModelYear = Int("car.year") ?? 0;
            draft.Car.Km = Int("car.km") ?? 0;
            var isPetrolLpg = string.Equals(Value("car.fuel"), "BenzinLpg", StringComparison.Ordinal);
            draft.Car.Fuel = isPetrolLpg
                ? FuelType.Benzin
                : Parsed<FuelType>("car.fuel") ?? FuelType.Benzin;
            draft.Car.Transmission = Parsed<TransmissionType>("car.transmission") ?? TransmissionType.Manuel;
            draft.Car.Drivetrain = Parsed<DrivetrainType>("car.drivetrain") ?? DrivetrainType.OndenCekis;
            draft.Car.BodyType = Value("car.body") ?? "";
            draft.Car.Color = Value("car.color") ?? "";
            draft.Car.HasLpg = isPetrolLpg;
            draft.Car.HasHeavyDamageRecord = Bool("car.heavyDamage");
            draft.Car.AcceptsTradeIn = Bool("car.tradein");

            var panels = new Dictionary<string, CarPanelCondition>();
            foreach (var (key, _) in CarPanels)
            {
                if (Parsed<CarPanelCondition>($"car.panel.{key}") is { } panelCondition)
                {
                    panels[key] = panelCondition;
                }
            }

            draft.Car.PanelConditionsJson = panels.Count == 0 ? null : JsonSerializer.Serialize(panels);
            draft.Car.PanelsDeclared = panels.Count;
            draft.Car.PanelsOriginal = panels.Count(x => x.Value == CarPanelCondition.Original);
            draft.Car.PanelsLocallyPainted = panels.Count(x => x.Value == CarPanelCondition.LocallyPainted);
            draft.Car.PanelsPainted = panels.Count(x => x.Value == CarPanelCondition.Painted);
            draft.Car.PanelsReplaced = panels.Count(x => x.Value == CarPanelCondition.Replaced);
            draft.Car.HasDamageRecord = draft.Car.HasHeavyDamageRecord
                || panels.Any(x => x.Value != CarPanelCondition.Original);
        }
        else if (IsPhoneCategory(categorySlug))
        {
            draft.Phone ??= new PhoneDetail
            {
                ListingId = draft.Id, Brand = "", BrandKey = "", Model = "", ModelKey = "", ModelSlug = "", Color = ""
            };

            draft.Phone.Brand = Chosen("phone.brand") ?? "";
            draft.Phone.BrandKey = (Chosen("phone.brand") ?? "").ToUpperInvariant();
            draft.Phone.Model = Chosen("phone.model") ?? "";
            draft.Phone.ModelKey = (Chosen("phone.model") ?? "").ToUpperInvariant();
            draft.Phone.ModelSlug = Slug.From(Chosen("phone.model") ?? "model", 48);
            draft.Phone.Color = Chosen("phone.color") ?? "";
            draft.Phone.StorageGb = Int("phone.storage");
            draft.Phone.BatteryPctLow = Int("phone.battery");
            draft.Phone.Warranty = Parsed<PhoneWarrantyType>("phone.warranty") ?? PhoneWarrantyType.Yok;
            draft.Phone.Has5g = OptionalBool("phone.5g");
        }
        else if (IsComputerCategory(categorySlug))
        {
            draft.Computer ??= new ComputerDetail
            {
                ListingId = draft.Id,
                Brand = "",
                BrandKey = ""
            };

            var brand = Chosen("computer.brand") ?? "";
            var partType = Chosen("computer.type");

            draft.Computer.Brand = brand;
            draft.Computer.BrandKey = brand.ToUpperInvariant();
            draft.Computer.RamGb = Int("computer.ram");
            draft.Computer.ScreenInches = Decimal("computer.screen");
            draft.Computer.PartType = partType;
            draft.Computer.PartTypeLabel = partType is null
                ? null
                : computerCatalog?.PartTypes.FirstOrDefault(option =>
                    string.Equals(option.Value, partType, StringComparison.OrdinalIgnoreCase))?.Label ?? partType;
            draft.Computer.HasWarranty = OptionalBool("computer.warranty");
        }
    }
}
