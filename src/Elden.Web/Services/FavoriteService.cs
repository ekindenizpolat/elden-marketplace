using Elden.Web.Data;
using Elden.Web.Formatting;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Favoriler (1i). Kalp düğmesi iyimser çalışır (arayüz önce boyar, sonra kaydeder) — bu yüzden
/// iki uç da tekrar çağrılmaya dayanıklıdır: var olanı eklemek ve olmayanı silmek hata değildir.
/// </summary>
public class FavoriteService(EldenDbContext db, ImageStorage storage, NotificationService notifications)
{
    /// <summary>Fiyat rozetinin eşiği: kaydedilen fiyata göre %5 ve üzeri değişim.</summary>
    public const int DropThresholdPercent = 5;

    /// <summary>
    /// <paramref name="filter"/> null = tümü, "dusenler" = fiyatı düşenler,
    /// diğer her değer bir kök kategori slug'ı ("vasita", "elektronik").
    /// </summary>
    public async Task<FavoritesResult> GetFavoritesAsync(
        Guid userId, string? filter = null, CancellationToken cancellationToken = default)
    {
        // Taslak hiçbir zaman favorilenemez; reddedilen ilan da gösterilmez.
        var rows = await db.Favorites
            .AsNoTracking()
            .Where(f => f.UserId == userId
                        && f.Listing!.Status != ListingStatus.Taslak
                        && f.Listing.Status != ListingStatus.Reddedildi)
            .OrderByDescending(f => f.CreatedAt)
            .Select(f => new
            {
                f.PriceBaseline,
                f.PriceChangedAt,
                Listing = new
                {
                    f.Listing!.Id,
                    f.Listing.Slug,
                    f.Listing.Title,
                    f.Listing.Price,
                    f.Listing.City,
                    f.Listing.District,
                    f.Listing.Condition,
                    f.Listing.CreatedAt,
                    f.Listing.Status,
                    CategorySlug = f.Listing.Category!.Slug,
                    ImageCount = f.Listing.Import == null ? 0 : f.Listing.Import.ImageCount,
                    CoverKey = f.Listing.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
                }
            })
            .ToListAsync(cancellationToken);

        // Kök kategori adları çipler için: "vasita" → "Vasıta".
        var rootNames = await db.Categories
            .AsNoTracking()
            .Where(c => !c.Slug.Contains("/"))
            .ToDictionaryAsync(c => c.Slug, c => c.Name, cancellationToken);

        var all = rows
            .Select(r =>
            {
                var rootSlug = r.Listing.CategorySlug.Split('/')[0];

                // Görülmemiş değişim küçük olsa da rozetlenir: bildirimin bir karşılığı olsun.
                var isNew = r.PriceChangedAt is not null && r.Listing.Status == ListingStatus.Yayinda;

                return new FavoriteCardDto(
                    new ListingCardDto(
                        r.Listing.Id, r.Listing.Slug, r.Listing.Title, r.Listing.Price,
                        r.Listing.City, r.Listing.District, r.Listing.Condition, r.Listing.CreatedAt,
                        r.Listing.ImageCount, DistanceKm: null,
                        r.Listing.CoverKey == null ? null : storage.GetUrl(r.Listing.CoverKey, ImageSize.Card)),
                    r.PriceBaseline,
                    ChangePercent(r.PriceBaseline, r.Listing.Price, r.Listing.Status, isNew),
                    isNew,
                    r.Listing.Status,
                    rootSlug,
                    rootNames.GetValueOrDefault(rootSlug, rootSlug));
            })
            .ToList();

        var droppedCount = all.Count(f => f.Dropped);

        var chips = all
            .GroupBy(f => f.RootCategorySlug)
            .OrderBy(g => g.Key)
            .Select(g => new FavoriteChip(g.First().RootCategoryName, g.Key, g.Count()))
            .ToList();

        var items = filter switch
        {
            null or "" => all,
            "dusenler" => all.Where(f => f.Dropped).ToList(),
            var slug => all.Where(f => f.RootCategorySlug == slug).ToList()
        };

        await ClearPriceChangesAsync(userId, items, cancellationToken);

        return new FavoritesResult(items, all.Count, droppedCount, chips, filter);
    }

    /// <summary>
    /// Yayındaki bir ilanın fiyatı değişince ilanı favorileyen herkese işaret bırakır.
    /// Favori kartındaki vurgu ve sol sütundaki rozet bundan beslenir; ayrıca zile bir
    /// satır düşer — favorilerini açmayan kullanıcı da haberdar olsun.
    /// </summary>
    /// <param name="previousPrice">
    /// Değişiklikten <b>önceki</b> fiyat. Karşılaştırma tabanı buna çekilir: rozet her zaman
    /// son hareketi anlatır, favoriye eklendiği günü değil.
    /// </param>
    public async Task<int> MarkPriceChangedAsync(
        Guid listingId, decimal previousPrice, DateTime changedAt, CancellationToken cancellationToken = default)
    {
        // Taban herkeste aynı değere çekilir ve bu doğrudur: sonradan favorileyen kullanıcının
        // kaydettiği fiyat da zaten ilanın o anki fiyatı, yani aynı "önceki fiyat".
        var marked = await db.Favorites
            .Where(f => f.ListingId == listingId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(f => f.PriceChangedAt, changedAt)
                      .SetProperty(f => f.PriceBaseline, previousPrice),
                cancellationToken);

        if (marked == 0)
        {
            return 0;
        }

        var listing = await db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId)
            .Select(l => new { l.Title, l.Slug, l.Price, l.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (listing is null)
        {
            return marked;
        }

        // Kaydedilen fiyat kişiden kişiye değişir; ortak metin yönü değil olayı söyler,
        // yüzdeyi favori kartı kişiye göre hesaplar.
        var watchers = await db.Favorites
            .AsNoTracking()
            .Where(f => f.ListingId == listingId)
            .Select(f => f.UserId)
            .ToListAsync(cancellationToken);

        await notifications.PushManyAsync(
            watchers,
            NotificationKind.FiyatDegisti,
            "Favorindeki ilanın fiyatı değişti",
            $"{listing.Title} · yeni fiyat {Turkish.Money(listing.Price)}",
            $"/ilan/{listing.Slug}-{listing.Id}",
            listingId,
            cancellationToken);

        return marked;
    }

    /// <summary>Kalplerin dolu çizilmesi için: kullanıcının favori ilan kimlikleri.</summary>
    public async Task<IReadOnlySet<Guid>> GetFavoriteIdsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var ids = await db.Favorites
            .AsNoTracking()
            .Where(f => f.UserId == userId)
            .Select(f => f.ListingId)
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    public async Task<Result> AddAsync(Guid userId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var exists = await db.Favorites
            .AnyAsync(f => f.UserId == userId && f.ListingId == listingId, cancellationToken);

        if (exists)
        {
            return Result.Success();
        }

        var listing = await db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId && l.Status != ListingStatus.Taslak)
            .Select(l => new { l.Price })
            .FirstOrDefaultAsync(cancellationToken);

        if (listing is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        db.Favorites.Add(new Favorite
        {
            UserId = userId,
            ListingId = listingId,
            // İlk taban kaydedilen fiyattır; sonraki her değişiklikte ilerler.
            PriceBaseline = listing.Price
        });

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task RemoveAsync(Guid userId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var favorite = await db.Favorites
            .FirstOrDefaultAsync(f => f.UserId == userId && f.ListingId == listingId, cancellationToken);

        if (favorite is not null)
        {
            db.Favorites.Remove(favorite);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Ekranda gösterilen değişimler okundu sayılır — vurgu bir kez çıkar. Süzgeç varsa
    /// yalnızca görünen kartlar temizlenir; görülmeyen favorinin rozeti yerinde kalır.
    /// </summary>
    private async Task ClearPriceChangesAsync(
        Guid userId, IReadOnlyList<FavoriteCardDto> shown, CancellationToken cancellationToken)
    {
        var seen = shown.Where(f => f.IsPriceChangeNew).Select(f => f.Card.Id).ToList();

        if (seen.Count == 0)
        {
            return;
        }

        await db.Favorites
            .Where(f => f.UserId == userId && seen.Contains(f.ListingId))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.PriceChangedAt, (DateTime?)null), cancellationToken);
    }

    private static int? ChangePercent(decimal baseline, decimal currentPrice, ListingStatus status, bool isNew)
    {
        // Satılmış ya da süresi dolmuş ilanda fiyat rozeti anlamsız.
        if (status != ListingStatus.Yayinda || baseline <= 0 || currentPrice == baseline)
        {
            return null;
        }

        var percent = (int)Math.Round((currentPrice - baseline) / baseline * 100);

        // Görülmemiş değişim küçük olsa da gösterilir; eskisi ancak eşiği geçerse rozetlenir.
        return isNew || Math.Abs(percent) >= DropThresholdPercent ? percent : null;
    }
}
