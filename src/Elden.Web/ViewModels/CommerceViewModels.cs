using System.ComponentModel.DataAnnotations;
using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <param name="ListingTitle">Hizmetin uygulanacağı ilan — sepette hangi ilan olduğu görünsün.</param>
public record CartLineDto(
    Guid Id,
    Guid ServiceProductId,
    string ProductName,
    decimal UnitPrice,
    decimal VatRate,
    /// <summary>Ek ilan hakkı satırlarında boştur — hak bir ilana değil kategoriye alınır.</summary>
    Guid? ListingId,
    string? ListingTitle,
    string? ListingSlug,
    string? CategorySlug)
{
    public decimal VatAmount => decimal.Round(UnitPrice * VatRate, 2, MidpointRounding.AwayFromZero);
    public decimal LineTotal => UnitPrice + VatAmount;
}

/// <summary>Sepetin tamamı. Toplamlar satırlardan türetilir; ayrıca saklanmaz.</summary>
public record CartDto(IReadOnlyList<CartLineDto> Lines)
{
    public bool IsEmpty => Lines.Count == 0;

    /// <summary>KDV hariç toplam.</summary>
    public decimal Subtotal => Lines.Sum(line => line.UnitPrice);

    public decimal VatTotal => Lines.Sum(line => line.VatAmount);

    public decimal Total => Subtotal + VatTotal;
}

/// <summary>
/// Fatura bilgisi formu. Alanlar ERP'nin istediği zorunlu alanların birebir karşılığı:
/// TCKN/VKN, cari unvan ve açık adres — üçü de e-Fatura için yasal zorunluluk.
/// </summary>
public class BillingFormViewModel
{
    public BillingKind Kind { get; set; } = BillingKind.Bireysel;

    [Required(ErrorMessage = "TC kimlik ya da vergi numaranı yazar mısın?")]
    [Display(Name = "TCKN / VKN")]
    public string TaxNumber { get; set; } = "";

    [Required(ErrorMessage = "Faturadaki adı yazar mısın?")]
    [StringLength(200, MinimumLength = 3, ErrorMessage = "Ad ya da unvan çok kısa.")]
    public string LegalName { get; set; } = "";

    /// <summary>
    /// Vergi dairesi. Kurumsalda zorunlu — cari kartı ERP'de bu bilgi olmadan açılmıyor.
    /// Zorunluluk türe bağlı olduğu için burada değil serviste denetlenir.
    /// </summary>
    [StringLength(120, ErrorMessage = "Vergi dairesi çok uzun.")]
    [Display(Name = "Vergi dairesi")]
    public string? TaxOffice { get; set; }

    [Required(ErrorMessage = "Açık adres e-fatura için zorunlu.")]
    [StringLength(500, MinimumLength = 10, ErrorMessage = "Açık adres en az 10 karakter olmalı.")]
    public string Address { get; set; } = "";

    [Required(ErrorMessage = "İl seçer misin?")]
    public string City { get; set; } = "";

    public string? District { get; set; }

    /// <summary>Formdaki il/ilçe seçicilerinin kaynağı.</summary>
    public IReadOnlyList<ProvinceDto> Provinces { get; set; } = [];
}

/// <summary>Ödeme formu. Kart alanları hiçbir yere kaydedilmez, yalnızca cepheye geçer.</summary>
public class PaymentFormViewModel
{
    [Required(ErrorMessage = "Kart numarasını yazar mısın?")]
    public string CardNumber { get; set; } = "";

    [Required(ErrorMessage = "Kart üzerindeki adı yazar mısın?")]
    public string HolderName { get; set; } = "";

    [Required(ErrorMessage = "Ay?")]
    [RegularExpression("^(0[1-9]|1[0-2])$", ErrorMessage = "Ay 01-12 arası olmalı.")]
    public string ExpiryMonth { get; set; } = "";

    [Required(ErrorMessage = "Yıl?")]
    [RegularExpression("^[0-9]{2}$", ErrorMessage = "Yıl iki haneli olmalı.")]
    public string ExpiryYear { get; set; } = "";

    [Required(ErrorMessage = "CVV?")]
    [RegularExpression("^[0-9]{3,4}$", ErrorMessage = "CVV 3 ya da 4 haneli.")]
    public string SecurityCode { get; set; } = "";

    /// <summary>
    /// Form basılırken üretilir, gizli alanda taşınır. Aynı anahtarla ikinci gönderim
    /// tahsilat yapmaz — çift tıklama ve geri tuşuyla tekrar gönderme çift ödeme üretmesin.
    /// </summary>
    public string IdempotencyKey { get; set; } = "";
}

/// <summary>Ödeme ekranının tamamı: ne ödeneceği, kime faturalanacağı ve kart formu.</summary>
public class CheckoutViewModel
{
    public required CartDto Cart { get; init; }

    /// <summary>Fatura bilgisi yoksa ödeme adımı açılmaz; ekran forma yönlendirir.</summary>
    public BillingProfile? Billing { get; init; }

    public PaymentFormViewModel Payment { get; set; } = new();

    public bool CanPay => Billing is not null && !Cart.IsEmpty;
}

/// <param name="Products">Bir ilan için satın alınabilecek hizmetler.</param>
public record ListingServicesViewModel(
    Guid ListingId,
    string ListingTitle,
    DateTime? FeaturedUntil,
    IReadOnlyList<ServiceProduct> Products);

/// <summary>Bir dalda yayın kotasının anlık durumu.</summary>
/// <param name="Published">Kotayı kullanan ilan sayısı (yayında + satıldı).</param>
/// <param name="Limit">Ücretsiz kota + süresi geçmemiş ek haklar.</param>
/// <param name="NextExpiry">En yakın biten ek hakkın zamanı; aktif ek hak yoksa null.</param>
public record QuotaState(bool Allowed, int Published, int Limit, DateTime? NextExpiry);

/// <param name="Published">Kotayı kullanan ilan sayısı (yayında + satıldı).</param>
/// <param name="Limit">Ücretsiz kota + süresi geçmemiş ek haklar.</param>
/// <param name="NextExpiry">En yakın biten ek hakkın zamanı; aktif ek hak yoksa null.</param>
public record CategoryQuotaDto(
    string CategoryName,
    string CategorySlug,
    int Published,
    int Limit,
    bool CanPublish,
    DateTime? NextExpiry = null)
{
    public int Remaining => Math.Max(0, Limit - Published);
}

/// <summary>Ek ilan hakkı ekranı: ürün ve kategori başına kota durumu.</summary>
public record ListingSlotViewModel(
    ServiceProduct Product,
    IReadOnlyList<CategoryQuotaDto> Quotas);
