using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services;

/// <summary>
/// Yönetim panelinin verisi.
///
/// Platform kullanıcılar arasındaki alışverişten pay <b>almaz</b> — ödeme ve kargo platform
/// dışında, alıcı ile satıcı arasında yürür. Gelir tek bir yerden gelir: satıcılara satılan
/// hizmetler (ilan öne çıkarma ve ek ilan hakkı). Panel de bunu okur; kaynağı sipariş
/// satırlarıdır (<see cref="OrderLine"/>), ilanın satış fiyatı değil.
///
/// Rakamların yanında kullanım da tutulur: gelir tek başına yanıltıcıdır, satın alınan
/// paketin kaç ilanı taşıdığı ve kaç satıcının ödeme yaptığı ayrı okunur.
/// </summary>
public class AdminService(EldenDbContext db, AdminErpService erp, IOptions<CommerceOptions> commerce)
{
    /// <summary>Genel bakışta gösterilen son sipariş sayısı.</summary>
    private const int RecentCount = 8;

    /// <summary>Sipariş listesinin üst sınırı — panel sayfalama istemeyecek kadar küçük.</summary>
    private const int OrderPageSize = 200;

    /// <summary>Gelir sayfasındaki ay sayısı.</summary>
    private const int MonthCount = 12;

    /// <summary>Ödemesi alınmış siparişler. Reddedilen ödeme sipariş bile yazmaz, yine de filtrelenir.</summary>
    private IQueryable<Order> PaidOrders =>
        db.Orders.AsNoTracking().Where(order => order.Status == OrderStatus.Odendi);

    private IQueryable<OrderLine> PaidLines =>
        db.OrderLines.AsNoTracking().Where(line => line.Order!.Status == OrderStatus.Odendi);

    public async Task<AdminDashboardViewModel> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var since = DateTime.UtcNow.AddDays(-30);
        var byProduct = await ProductRevenueAsync(cancellationToken);

        return new AdminDashboardViewModel(
            await TotalsAsync(PaidOrders, cancellationToken),
            await TotalsAsync(PaidOrders.Where(order => order.PaidAt >= since), cancellationToken),
            SplitOf(byProduct),
            byProduct,
            await UsageAsync(cancellationToken),
            await OrdersAsync(RecentCount, cancellationToken),
            await erp.GetStatusAsync(cancellationToken));
    }

    public async Task<AdminOrdersViewModel> GetOrdersAsync(CancellationToken cancellationToken = default) =>
        new(await OrdersAsync(OrderPageSize, cancellationToken),
            await TotalsAsync(PaidOrders, cancellationToken));

    public async Task<AdminRevenueViewModel> GetRevenueAsync(CancellationToken cancellationToken = default)
    {
        var byProduct = await ProductRevenueAsync(cancellationToken);

        return new AdminRevenueViewModel(
            await TotalsAsync(PaidOrders, cancellationToken),
            SplitOf(byProduct),
            byProduct,
            await MonthsAsync(cancellationToken));
    }

    // — hizmet kataloğu —

    /// <summary>
    /// Satılan hizmetler ve her birinin şimdiye kadarki performansı. Fiyat burada
    /// düzenlenir: gelirin tek kaldıracı katalog fiyatı, komisyon oranı değil.
    /// </summary>
    public async Task<AdminCatalogViewModel> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        var products = await db.ServiceProducts
            .AsNoTracking()
            .OrderBy(product => product.SortOrder)
            .ToListAsync(cancellationToken);

        // Satış sayıları tek sorguda gelir; ürün başına sorgu atmak katalog büyüdükçe pahalı.
        var sales = await PaidLines
            .GroupBy(line => line.ServiceProductId)
            .Select(group => new
            {
                ProductId = group.Key,
                Count = group.Count(),
                Gross = group.Sum(line => line.LineTotal)
            })
            .ToListAsync(cancellationToken);

        var rows = products
            .Select(product =>
            {
                var sold = sales.FirstOrDefault(sale => sale.ProductId == product.Id);

                return new AdminProductViewModel(
                    product.Id,
                    product.Code,
                    product.Name,
                    product.Description,
                    product.Kind,
                    product.DurationDays,
                    product.UnitPrice,
                    product.VatRate,
                    product.IsActive,
                    sold?.Count ?? 0,
                    sold?.Gross ?? 0);
            })
            .ToList();

        return new AdminCatalogViewModel(rows, commerce.Value.TestDurationMinutes);
    }

    /// <summary>
    /// Fiyat, KDV oranı ve satışta olup olmadığı. Değişiklik yalnızca bundan sonraki
    /// satın almalara işler — sipariş satırı fiyatın kopyasını taşıdığı için geçmiş
    /// faturalar dokunulmadan kalır.
    /// </summary>
    public async Task<Result> UpdateProductAsync(
        ServicePriceFormViewModel form, CancellationToken cancellationToken = default)
    {
        if (form.UnitPrice < 0)
        {
            return Result.Failure("Fiyat negatif olamaz.");
        }

        if (form.VatPercent is < 0 or > 100)
        {
            return Result.Failure("KDV oranı 0 ile 100 arasında olmalı.");
        }

        var product = await db.ServiceProducts
            .FirstOrDefaultAsync(item => item.Id == form.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure("Hizmet bulunamadı.");
        }

        product.UnitPrice = decimal.Round(form.UnitPrice, 2, MidpointRounding.AwayFromZero);

        // Ekranda yüzde girilir, tabloda oran durur: %20 → 0,20.
        product.VatRate = decimal.Round(form.VatPercent / 100m, 4, MidpointRounding.AwayFromZero);
        product.IsActive = form.IsActive;

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // — toplamlar —

    private static async Task<AdminRevenueTotals> TotalsAsync(
        IQueryable<Order> orders, CancellationToken cancellationToken) =>
        new(await orders.SumAsync(order => (decimal?)order.Subtotal, cancellationToken) ?? 0,
            await orders.SumAsync(order => (decimal?)order.VatTotal, cancellationToken) ?? 0,
            await orders.SumAsync(order => (decimal?)order.Total, cancellationToken) ?? 0,
            await orders.CountAsync(cancellationToken));

    private async Task<IReadOnlyList<AdminProductRevenueRow>> ProductRevenueAsync(
        CancellationToken cancellationToken)
    {
        // Ürün adı satırdan okunur: katalogdaki ad sonradan değişse de geçmiş gelir
        // kendi adıyla durur, iki ad iki satır olur.
        var rows = await PaidLines
            .GroupBy(line => new { line.ProductName, line.Kind })
            .Select(group => new
            {
                group.Key.ProductName,
                group.Key.Kind,
                Count = group.Count(),
                Net = group.Sum(line => line.UnitPrice),
                Gross = group.Sum(line => line.LineTotal)
            })
            .OrderByDescending(row => row.Gross)
            .ToListAsync(cancellationToken);

        var total = rows.Sum(row => row.Gross);

        return [.. rows.Select(row => new AdminProductRevenueRow(
            row.ProductName, row.Kind, row.Count, row.Net, row.Gross, Share(row.Gross, total)))];
    }

    private async Task<IReadOnlyList<AdminMonthRevenueRow>> MonthsAsync(CancellationToken cancellationToken)
    {
        var rows = await PaidOrders
            .Where(order => order.PaidAt != null)
            .GroupBy(order => new { order.PaidAt!.Value.Year, order.PaidAt!.Value.Month })
            .Select(group => new
            {
                group.Key.Year,
                group.Key.Month,
                Count = group.Count(),
                Net = group.Sum(order => order.Subtotal),
                Gross = group.Sum(order => order.Total)
            })
            .OrderByDescending(row => row.Year)
            .ThenByDescending(row => row.Month)
            .Take(MonthCount)
            .ToListAsync(cancellationToken);

        // Çubuklar en iyi aya göre ölçeklenir; toplamın payı değil, aylar arası oran okunur.
        var best = rows.Count == 0 ? 0 : rows.Max(row => row.Gross);

        return [.. rows.Select(row => new AdminMonthRevenueRow(
            row.Year, row.Month, row.Count, row.Net, row.Gross, Share(row.Gross, best)))];
    }

    private static AdminRevenueSplit SplitOf(IReadOnlyList<AdminProductRevenueRow> rows)
    {
        var promotion = rows.Where(row => row.Kind == ServiceKind.OneCikarma).Sum(row => row.Gross);
        var allowance = rows.Where(row => row.Kind == ServiceKind.EkIlanHakki).Sum(row => row.Gross);

        return new AdminRevenueSplit(promotion, allowance, Share(promotion, promotion + allowance));
    }

    // — kullanım —

    private async Task<AdminUsageViewModel> UsageAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var published = await db.Listings
            .CountAsync(listing => listing.Status == ListingStatus.Yayinda, cancellationToken);

        var featured = await db.Listings.CountAsync(
            listing => listing.Status == ListingStatus.Yayinda && listing.FeaturedUntil > now,
            cancellationToken);

        var soldPromotions = await PaidLines.CountAsync(
            line => line.Kind == ServiceKind.OneCikarma, cancellationToken);

        var activeAllowances = await db.ListingAllowances
            .CountAsync(allowance => allowance.ExpiresAt > now, cancellationToken);

        var soldAllowances = await db.ListingAllowances.CountAsync(cancellationToken);

        var payingSellers = await PaidOrders
            .Select(order => order.UserId)
            .Distinct()
            .CountAsync(cancellationToken);

        var sellers = await db.Listings
            .Where(listing => listing.Status != ListingStatus.Taslak)
            .Select(listing => listing.SellerId)
            .Distinct()
            .CountAsync(cancellationToken);

        return new AdminUsageViewModel(
            published,
            featured,
            soldPromotions,
            activeAllowances,
            soldAllowances,
            payingSellers,
            sellers,
            Share(payingSellers, sellers),
            await CategoryUsageAsync(now, cancellationToken));
    }

    /// <summary>
    /// Kök dal başına kullanım. Kota da hak da dal düzeyinde tutulduğu için burada da
    /// dal düzeyinde sayılır; kök sayısı iki üç olduğundan dal başına sorgu ucuz.
    /// </summary>
    private async Task<IReadOnlyList<AdminCategoryUsageRow>> CategoryUsageAsync(
        DateTime now, CancellationToken cancellationToken)
    {
        var roots = await db.Categories
            .AsNoTracking()
            .Where(category => category.ParentId == null && category.IsActive)
            .OrderBy(category => category.SortOrder)
            .Select(category => new { category.Name, category.Slug })
            .ToListAsync(cancellationToken);

        var rows = new List<AdminCategoryUsageRow>();

        foreach (var root in roots)
        {
            var featured = await db.Listings.CountAsync(
                listing => listing.Category != null
                           && (listing.Category.Slug == root.Slug
                               || listing.Category.Slug.StartsWith(root.Slug + "/"))
                           && listing.Status == ListingStatus.Yayinda
                           && listing.FeaturedUntil > now,
                cancellationToken);

            var active = await db.ListingAllowances.CountAsync(
                allowance => allowance.CategorySlug == root.Slug && allowance.ExpiresAt > now,
                cancellationToken);

            var sold = await db.ListingAllowances.CountAsync(
                allowance => allowance.CategorySlug == root.Slug, cancellationToken);

            rows.Add(new AdminCategoryUsageRow(root.Name, root.Slug, featured, active, sold));
        }

        return rows;
    }

    // — siparişler —

    private async Task<IReadOnlyList<AdminOrderViewModel>> OrdersAsync(
        int take, CancellationToken cancellationToken) =>
        await db.Orders
            .AsNoTracking()
            .OrderByDescending(order => order.CreatedAt)
            .Take(take)
            .Select(order => new AdminOrderViewModel(
                order.Id,
                db.Users.Where(user => user.Id == order.UserId)
                    .Select(user => user.DisplayName ?? user.UserName ?? "Kullanıcı")
                    .FirstOrDefault() ?? "Kullanıcı",
                order.LegalName,
                order.BillingKind,
                order.Status,
                order.CreatedAt,
                order.PaidAt,
                order.Subtotal,
                order.VatTotal,
                order.Total,
                order.MaskedCard,
                order.ErpAccountCode,
                order.ErpSentAt,
                order.ErpPayloadJson != null,
                order.Lines
                    .Select(line => new AdminOrderLineViewModel(
                        line.ProductName,
                        line.Kind,
                        line.DurationDays,
                        line.ListingId,
                        db.Listings.Where(listing => listing.Id == line.ListingId)
                            .Select(listing => listing.Title)
                            .FirstOrDefault(),
                        line.CategorySlug,
                        line.UnitPrice,
                        line.VatAmount,
                        line.LineTotal))
                    .ToList()))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Yüzde payı — sıfıra bölünmez, ekranda çubuk genişliği olarak da kullanılır.
    /// Toplamın kendisi sıfırken pay da sıfırdır ("henüz veri yok" hâli).
    /// </summary>
    public static decimal Share(decimal part, decimal total) =>
        total <= 0 ? 0 : decimal.Round(part * 100m / total, 1, MidpointRounding.AwayFromZero);
}
