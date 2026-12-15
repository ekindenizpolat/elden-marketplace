using System.ComponentModel.DataAnnotations;
using Elden.Web.Models;

namespace Elden.Web.ViewModels;

public class AdminLoginViewModel
{
    [Required(ErrorMessage = "Kullanıcı adını yaz.")]
    public string Username { get; set; } = "";

    [Required(ErrorMessage = "Şifreni yaz.")]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

// — gelir —

/// <summary>
/// Bir dönemin para özeti. Platform kullanıcıların alışverişinden pay almadığı için burada
/// "satış hacmi" diye bir şey yok: rakamlar yalnızca satıcılara satılan hizmetlerden gelir.
/// KDV ayrı taşınır — kasaya giren tutarın bir kısmı devletin.
/// </summary>
public record AdminRevenueTotals(decimal Net, decimal Vat, decimal Gross, int OrderCount)
{
    public static readonly AdminRevenueTotals Empty = new(0, 0, 0, 0);

    /// <summary>Sipariş başına ortalama tahsilat (KDV dahil).</summary>
    public decimal AverageOrder =>
        OrderCount == 0 ? 0 : decimal.Round(Gross / OrderCount, 2, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Hizmet başına satış. Ürün adı sipariş satırından okunur, katalogdan değil: fiyat ya da
/// ad sonradan değişse de geçmiş gelir kendi adıyla durur.
/// </summary>
public record AdminProductRevenueRow(
    string ProductName,
    ServiceKind Kind,
    int SoldCount,
    decimal Net,
    decimal Gross,
    decimal Share);

/// <summary>Aylık gelir çubuğu — hangi ayın ne getirdiği.</summary>
public record AdminMonthRevenueRow(int Year, int Month, int OrderCount, decimal Net, decimal Gross, decimal Share)
{
    public string Label => new DateTime(Year, Month, 1).ToString("MMMM yyyy");
}

/// <summary>Gelirin iki gelir kalemi arasındaki dağılımı.</summary>
public record AdminRevenueSplit(decimal PromotionGross, decimal AllowanceGross, decimal PromotionShare)
{
    public decimal AllowanceShare => 100m - PromotionShare;
}

// — kullanım —

/// <summary>Kök kategori başına kullanım: kaç ilan öne çıkmış, kaç ek hak işliyor.</summary>
public record AdminCategoryUsageRow(
    string CategoryName,
    string CategorySlug,
    int FeaturedListings,
    int ActiveAllowances,
    int SoldAllowances);

/// <summary>
/// Paranın değil kullanımın özeti: hizmetin kaç ilanda çalıştığı, kaç satıcının ödeme
/// yaptığı. Gelir tek başına yanıltıcı — bir aylık paketin kaç ilanı taşıdığı buradan okunur.
/// </summary>
public record AdminUsageViewModel(
    int PublishedListings,
    int FeaturedNow,
    int SoldPromotions,
    int ActiveAllowances,
    int SoldAllowances,
    int PayingSellers,
    int SellersWithListings,
    decimal PayingShare,
    IReadOnlyList<AdminCategoryUsageRow> Categories);

// — siparişler —

public record AdminOrderLineViewModel(
    string ProductName,
    ServiceKind Kind,
    int DurationDays,
    Guid? ListingId,
    string? ListingTitle,
    string? CategorySlug,
    decimal UnitPrice,
    decimal VatAmount,
    decimal LineTotal)
{
    /// <summary>Hizmetin uygulandığı yer: öne çıkarmada ilan, ek hakta kategori dalı.</summary>
    public string Target => ListingTitle ?? (CategorySlug is null ? "—" : $"{CategorySlug} dalı");
}

public record AdminOrderViewModel(
    Guid Id,
    string Buyer,
    string LegalName,
    BillingKind BillingKind,
    OrderStatus Status,
    DateTime CreatedAt,
    DateTime? PaidAt,
    decimal Subtotal,
    decimal VatTotal,
    decimal Total,
    string? MaskedCard,
    string? ErpAccountCode,
    DateTime? ErpSentAt,
    bool HasErpPayload,
    IReadOnlyList<AdminOrderLineViewModel> Lines)
{
    /// <summary>Ekranda okunur sipariş numarası; tam kimlik satır detayında durur.</summary>
    public string Number => "SP-" + Id.ToString("N")[..8].ToUpperInvariant();

    /// <summary>Faturası hazır ama ERP'ye ulaşmamış sipariş — kuyrukta bekliyor demektir.</summary>
    public bool ErpPending => HasErpPayload && ErpSentAt is null;
}

public record AdminOrdersViewModel(IReadOnlyList<AdminOrderViewModel> Orders, AdminRevenueTotals Totals);

// — hizmet kataloğu —

public record AdminProductViewModel(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    ServiceKind Kind,
    int DurationDays,
    decimal UnitPrice,
    decimal VatRate,
    bool IsActive,
    int SoldCount,
    decimal Gross)
{
    public decimal VatPercent => decimal.Round(VatRate * 100m, 2);

    public decimal GrossPrice =>
        UnitPrice + decimal.Round(UnitPrice * VatRate, 2, MidpointRounding.AwayFromZero);
}

/// <param name="TestDurationMinutes">
/// Dolu ise satılan her hizmet gün yerine bu kadar dakika sürüyor demektir. Katalogdaki
/// "7 gün" başlıkları değişmediği için ekranda ayrıca söylenir.
/// </param>
public record AdminCatalogViewModel(
    IReadOnlyList<AdminProductViewModel> Products,
    int? TestDurationMinutes)
{
    public bool UsesTestDuration => TestDurationMinutes is > 0;
}

/// <summary>
/// Fiyat düzenleme formu. KDV ekranda yüzde girilir (20), tabloda oran saklanır (0,20) —
/// ikisini karıştırmamak için alan adı da farklı.
/// </summary>
public class ServicePriceFormViewModel
{
    public Guid Id { get; set; }

    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Fiyat 0 ile 1.000.000 arasında olmalı.")]
    public decimal UnitPrice { get; set; }

    [Range(typeof(decimal), "0", "100", ErrorMessage = "KDV oranı 0 ile 100 arasında olmalı.")]
    public decimal VatPercent { get; set; }

    public bool IsActive { get; set; }
}

// — ERP —

/// <summary>
/// Ucun o anki durumu. <paramref name="ClientAvailable"/> gerçek bağlantıyı değil,
/// istemcinin "sorguya cevap verebilir" halini söyler: günlükleyen istemcide bu ancak
/// benzetim açıkken doğrudur.
/// </summary>
public record AdminErpStatusViewModel(
    string ClientName,
    bool ClientAvailable,
    bool SimulateSuccess,
    int PendingInvoices,
    int SentInvoices,
    int PendingAccounts,
    int TotalAccounts,
    DateTime? OldestPendingAt);

/// <summary>ERP ayar tablosunun tek satırı: yapılandırma anahtarı, anlamı ve o anki değeri.</summary>
public record AdminErpFieldViewModel(string Key, string Label, string Value);

/// <summary>Kuyruktaki (ya da gönderilmiş) bir faturanın ERP tarafındaki karşılığı.</summary>
public record AdminErpQueueRow(
    Guid OrderId,
    string Number,
    string LegalName,
    string TaxNumber,
    string? AccountCode,
    DateTime CreatedAt,
    DateTime? SentAt,
    decimal Total,
    string? PayloadJson)
{
    public bool Pending => SentAt is null;
}

public record AdminErpAccountRow(
    string AccountCode,
    string LegalName,
    string TaxNumber,
    DateTime CreatedAt,
    DateTime? SentAt)
{
    public bool Pending => SentAt is null;
}

/// <param name="SampleAccountJson">
/// Örnek cari paketi. Gerçek siparişten değil, uydurma bir kayıttan üretilir: sözleşmenin
/// biçimi her zaman görünsün, kimse test ederken başkasının TCKN'sine bakmasın.
/// </param>
public record AdminErpViewModel(
    AdminErpStatusViewModel Status,
    IReadOnlyList<AdminErpFieldViewModel> Settings,
    IReadOnlyList<AdminErpQueueRow> Queue,
    IReadOnlyList<AdminErpAccountRow> Accounts,
    string SampleAccountJson,
    string SampleInvoiceJson);

// — genel bakış —

public record AdminDashboardViewModel(
    AdminRevenueTotals Revenue,
    AdminRevenueTotals LastThirtyDays,
    AdminRevenueSplit Split,
    IReadOnlyList<AdminProductRevenueRow> ByProduct,
    AdminUsageViewModel Usage,
    IReadOnlyList<AdminOrderViewModel> RecentOrders,
    AdminErpStatusViewModel Erp);

public record AdminRevenueViewModel(
    AdminRevenueTotals Totals,
    AdminRevenueSplit Split,
    IReadOnlyList<AdminProductRevenueRow> ByProduct,
    IReadOnlyList<AdminMonthRevenueRow> Months);
