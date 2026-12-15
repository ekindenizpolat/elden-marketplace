using Elden.Web.Data;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>Satıcı profili (1g).</summary>
public class SellerService(EldenDbContext db, AccountService accounts, ImageStorage storage)
{
    private const int GridSize = 24;
    private const int ShownReviewCount = 5;

    public async Task<SellerProfileDto?> GetProfileAsync(Guid sellerId, CancellationToken cancellationToken = default)
    {
        // Künyedeki halka 82 px — küçük türev burada bulanık kalır.
        var summaries = await accounts.GetUserSummariesAsync([sellerId], cancellationToken, ImageSize.Card);

        if (!summaries.TryGetValue(sellerId, out var user))
        {
            return null;
        }

        var mine = db.Listings.AsNoTracking().Where(l => l.SellerId == sellerId);

        var activeCount = await mine.CountAsync(l => l.Status == ListingStatus.Yayinda, cancellationToken);
        var soldCount = await mine.CountAsync(l => l.Status == ListingStatus.Satildi, cancellationToken);

        // Satıcının kendi sayfasında da öne çıkarılan ilanları üstte gösterir.
        var featuredNow = DateTime.UtcNow;

        var listings = await mine
            .Where(l => l.Status == ListingStatus.Yayinda)
            .OrderByDescending(l => l.FeaturedUntil != null && l.FeaturedUntil > featuredNow)
            .ThenByDescending(l => l.BumpedAt ?? l.CreatedAt)
            .Take(GridSize)
            .Select(l => new
            {
                l.Id, l.Slug, l.Title, l.Price, l.City, l.District, l.Condition, l.CreatedAt,
                ImageCount = l.Import == null ? 0 : l.Import.ImageCount,
                CoverKey = l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var reviewRows = await db.Reviews
            .AsNoTracking()
            .Where(r => r.SellerId == sellerId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new { r.AuthorId, r.Rating, r.Body, r.CreatedAt })
            .ToListAsync(cancellationToken);

        var authors = await accounts.GetUserSummariesAsync(
            reviewRows.Select(r => r.AuthorId).Distinct().ToList(), cancellationToken);

        var reviews = reviewRows
            .Take(ShownReviewCount)
            .Select(r => new SellerReviewDto(
                authors.TryGetValue(r.AuthorId, out var author) ? author.DisplayName : "Kullanıcı",
                r.Rating, r.Body, r.CreatedAt))
            .ToList();

        // Konum: profildeki adres, yoksa en yeni ilanın konumu.
        var city = user.City;
        var district = user.District;

        if (string.IsNullOrWhiteSpace(city) && listings.Count > 0)
        {
            city = listings[0].City;
            district = listings[0].District;
        }

        return new SellerProfileDto(
            user.Id,
            user.DisplayName,
            user.Initials,
            user.AvatarUrl,
            user.Bio,
            city,
            district,
            user.CreatedAt,
            user.LastSeenAt,
            reviewRows.Count > 0 ? Math.Round((decimal)reviewRows.Average(r => r.Rating), 1) : null,
            reviewRows.Count,
            activeCount,
            soldCount,
            listings.Select(l => new ListingCardDto(
                    l.Id, l.Slug, l.Title, l.Price, l.City, l.District, l.Condition, l.CreatedAt,
                    l.ImageCount, DistanceKm: null,
                    l.CoverKey == null ? null : storage.GetUrl(l.CoverKey, ImageSize.Card)))
                .ToList(),
            reviews);
    }
}
