using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// İlanlarım paneli (1j): sekmeli liste + satır aksiyonları.
/// Aksiyonların hepsi sahiplik doğrular; başkasının ilanı "bulunamadı" sayılır.
/// </summary>
public class MyListingService(
    EldenDbContext db,
    ImageStorage storage,
    MessageService messages,
    CheckoutService checkout)
{
    /// <summary>Sekme = ilan durumu.</summary>
    public async Task<MyListingsResult> GetAsync(
        Guid sellerId, ListingStatus tab = ListingStatus.Yayinda, CancellationToken cancellationToken = default)
    {
        var mine = db.Listings.AsNoTracking().Where(l => l.SellerId == sellerId);

        // Öne çıkarma süresi dolmuş mu, sorgu anında karşılaştırılır — temizlik işi gerekmez.
        var featuredNow = DateTime.UtcNow;

        var counts = await mine
            .GroupBy(l => l.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

        var rows = await mine
            .Where(l => l.Status == tab)
            .OrderByDescending(l => l.FeaturedUntil != null && l.FeaturedUntil > featuredNow)
            .ThenByDescending(l => l.BumpedAt ?? l.PublishedAt ?? l.CreatedAt)
            .Select(l => new
            {
                l.Id,
                l.Slug,
                l.Title,
                l.Price,
                l.ViewCount,
                l.Status,
                l.CreatedAt,
                l.PublishedAt,
                l.BumpedAt,
                l.SoldAt,
                l.FeaturedUntil,
                l.ModerationNote,
                MessageCount = db.Conversations.Count(c => c.ListingId == l.Id),
                CoverKey = l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var totalViews = await mine.SumAsync(l => l.ViewCount, cancellationToken);
        var totalMessages = await db.Conversations.CountAsync(c => c.SellerId == sellerId, cancellationToken);

        return new MyListingsResult(
            rows.Select(r => new MyListingRowDto(
                    r.Id, r.Slug, r.Title,
                    r.CoverKey == null ? null : storage.GetUrl(r.CoverKey, ImageSize.Thumb),
                    r.Price, r.ViewCount, r.MessageCount, r.Status,
                    r.CreatedAt, r.PublishedAt, r.BumpedAt, r.SoldAt, r.FeaturedUntil, r.ModerationNote))
                .ToList(),
            counts,
            totalViews,
            totalMessages,
            tab);
    }

    /// <summary>
    /// Satıldı işareti alıcıyı da ilgilendirir: ilanı konuştuğu her sohbete sistem mesajı
    /// düşer. Dönen liste denetleyicinin canlı yayınlayacağı mesajlardır.
    ///
    /// Platformun bu satıştan alacağı bir şey yok — ödeme ve teslimat platform dışında
    /// yürüyor, gelir yalnızca satıcıya satılan hizmetlerden geliyor. İşaret bu yüzden
    /// yalnızca ilanın durumunu ve sohbetleri ilgilendirir.
    /// </summary>
    public async Task<Result<IReadOnlyList<PostedSystemMessage>>> MarkSoldAsync(
        Guid sellerId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await LoadAsync(sellerId, listingId, cancellationToken);

        if (listing is null || listing.Status != ListingStatus.Yayinda)
        {
            return Result<IReadOnlyList<PostedSystemMessage>>.Failure(
                "Yayında olmayan ilan satıldı olarak işaretlenemez.");
        }

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.Satildi;
        listing.SoldAt = now;
        listing.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        return Result<IReadOnlyList<PostedSystemMessage>>.Success(
            await messages.AnnounceAsync(listingId, "Satıcı bu ilanı satıldı olarak işaretledi.", cancellationToken));
    }

    /// <summary>
    /// Yayından kaldırma ayrı bir durum tutmaz: ilan SuresiDoldu'ya çekilir ve
    /// "Süresi doldu" sekmesinden tekrar yayınlanabilir.
    /// </summary>
    public async Task<Result> UnpublishAsync(Guid sellerId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await LoadAsync(sellerId, listingId, cancellationToken);

        if (listing is null || listing.Status != ListingStatus.Yayinda)
        {
            return Result.Failure("İlan zaten yayında değil.");
        }

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.SuresiDoldu;
        listing.ExpiresAt = now;
        listing.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Süresi dolmuş ya da satılmış ilanı tekrar yayına alır — ilan artık satılmamış sayılır.
    /// Satılmış bir ilanın tek durum değişikliği budur; düzenleme akışı
    /// (<see cref="DraftService.PublishAsync"/>) ilanı yayına döndürmez.
    /// </summary>
    public async Task<Result<IReadOnlyList<PostedSystemMessage>>> RepublishAsync(
        Guid sellerId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await LoadAsync(sellerId, listingId, cancellationToken);

        if (listing is null || listing.Status is not (ListingStatus.SuresiDoldu or ListingStatus.Satildi))
        {
            return Result<IReadOnlyList<PostedSystemMessage>>.Failure(
                "Yalnızca süresi dolmuş ya da satılmış ilan tekrar yayınlanabilir.");
        }

        // Satıldı bilgisi sohbete düştüğü için geri alınışı da düşmeli — yoksa sohbet yalan söyler.
        var wasSold = listing.Status == ListingStatus.Satildi;

        // Kota denetimi burada da yapılır. Satılmış ilan kotayı zaten kullanıyor, yayına
        // dönmesi sayıyı değiştirmez; süresi dolmuş ilan ise saymıyordu — denetimsiz
        // bırakılırsa "yayından kaldır → yeni ilan ver → tekrar yayınla" ile ücretsiz
        // hak sınırsız çoğaltılabiliyordu.
        if (!wasSold && await QuotaBlockAsync(sellerId, listing, cancellationToken) is { } blocked)
        {
            return Result<IReadOnlyList<PostedSystemMessage>>.Failure(blocked);
        }

        var now = DateTime.UtcNow;
        listing.Status = ListingStatus.Yayinda;
        listing.PublishedAt = now;
        listing.ExpiresAt = now + DraftService.Lifetime;
        listing.SoldAt = null;
        listing.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        return Result<IReadOnlyList<PostedSystemMessage>>.Success(
            wasSold
                ? await messages.AnnounceAsync(listingId, "Satıcı bu ilanı tekrar satışa çıkardı.", cancellationToken)
                : []);
    }

    // Ücretsiz "öne çıkar" ucu kaldırıldı: sıralamayı öne taşımak artık satılan bir
    // hizmet (bkz. ServiceKind.OneCikarma). BumpedAt'i yalnızca ödeme sonrası
    // CheckoutService.ApplyServicesAsync tazeler.

    /// <summary>
    /// İlan yayına dönerse dalın kotası aşılıyor mu? Aşılıyorsa kullanıcıya gösterilecek
    /// metin döner, aşılmıyorsa null.
    /// </summary>
    private async Task<string?> QuotaBlockAsync(
        Guid sellerId, Listing listing, CancellationToken cancellationToken)
    {
        var slug = await db.Categories
            .Where(c => c.Id == listing.CategoryId)
            .Select(c => c.Slug)
            .FirstOrDefaultAsync(cancellationToken);

        if (slug is null)
        {
            return null;
        }

        var quota = await checkout.CanPublishAsync(sellerId, slug, cancellationToken);

        return quota.Allowed
            ? null
            : $"Bu dalda {quota.Limit} ilan hakkın var ve {quota.Published} tanesini kullandın. " +
              "Bu ilanı yayına döndürmek için \"Ek ilan hakkı\" sayfasından hak alman gerekiyor.";
    }

    private Task<Listing?> LoadAsync(Guid sellerId, Guid listingId, CancellationToken cancellationToken) =>
        db.Listings.FirstOrDefaultAsync(l => l.Id == listingId && l.SellerId == sellerId, cancellationToken);
}
