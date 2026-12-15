using System.ComponentModel.DataAnnotations;
using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>
/// 1f, 2. adımın formu. Kurallar yalnızca "Devam et"te (Details) denetlenir; otomatik
/// taslak kaydı aynı modeli eksik veriyle de kabul eder — <c>ModelState</c> orada okunmaz.
/// </summary>
public class DraftDetailsForm
{
    [Required(ErrorMessage = "İlanına bir başlık yaz.")]
    [StringLength(70, ErrorMessage = "Başlık en fazla 70 karakter olabilir.")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Bir kategori seç.")]
    public Guid? CategoryId { get; set; }

    public ListingCondition? Condition { get; set; }

    [Required(ErrorMessage = "Ürünü birkaç cümleyle anlat.")]
    [StringLength(8000)]
    public string? Description { get; set; }

    /// <summary>Dolu ise akış taslak yerine bu ilan üzerinde çalışır (düzenleme modu).</summary>
    public Guid? ListingId { get; set; }
}

/// <summary>1f, 3. adımın formu. Aynı kural: zorunluluklar yalnızca yayınlarken denetlenir.</summary>
public class DraftPricingForm
{
    [Required(ErrorMessage = "Bir fiyat yaz.")]
    [ListingPrice]
    public decimal? Price { get; set; }

    public bool IsNegotiable { get; set; }

    public DeliveryOption Delivery { get; set; }

    [Required(ErrorMessage = "İl seç.")]
    public string? City { get; set; }

    [Required(ErrorMessage = "İlçe seç.")]
    public string? District { get; set; }

    public Guid? ListingId { get; set; }
}

/// <summary>Fiyatın iki ucu ayrı metinle uyarır — tasarımdaki ifadeler korunur.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ListingPriceAttribute : ValidationAttribute
{
    private const decimal Ceiling = 100_000_000m;

    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is not decimal price)
        {
            // Boşluğu [Required] bildirir.
            return ValidationResult.Success;
        }

        string? error = price switch
        {
            <= 0 => "Fiyat sıfırdan büyük olmalı.",
            > Ceiling => "Bu fiyat fazla yüksek görünüyor.",
            _ => null
        };

        return error is null ? ValidationResult.Success : new ValidationResult(error, [context.MemberName!]);
    }
}

/// <summary>İlan verme akışının (1f) her adımında okunan taslak durumu.</summary>
public record ListingDraftDto(
    Guid Id,
    string? Title,
    string? Description,
    Guid? CategoryId,
    string? CategoryName,
    IReadOnlyList<CategoryCrumb> CategoryPath,
    ListingCondition? Condition,
    decimal Price,
    bool IsNegotiable,
    DeliveryOption Delivery,
    string? City,
    string? District,
    IReadOnlyList<DraftPhotoDto> Photos,
    IReadOnlyList<DraftFieldDto> CategoryFields);

public record DraftPhotoDto(Guid Id, string ThumbUrl, string CardUrl, int Order);

/// <summary>Yayına alınan ilanın kanonik adresini kurmak için yeter: /ilan/{slug}-{id}.</summary>
public record PublishedListing(Guid Id, string Slug);

/// <summary>
/// Kategoriye özel alan. Otomobil ve telefon için tiplenmiş sütunlara,
/// diğer kategorilerde <see cref="ListingAttribute"/> torbasına yazılır.
/// </summary>
public record DraftFieldDto(
    string Name,
    string Label,
    string? Value,
    DraftFieldKind Kind,
    bool Required,
    IReadOnlyList<DraftFieldOption> Options,
    string? Placeholder = null,
    string? Suffix = null,
    /// <summary>Listede "Diğer" durur; seçilince yanına serbest metin kutusu açılır.</summary>
    bool AllowsOther = false)
{
    /// <summary>Kayıtlı değer listede yoksa kullanıcı onu "Diğer" ile yazmıştır.</summary>
    public bool UsesOther =>
        AllowsOther && !string.IsNullOrEmpty(Value) && !Options.Any(option => option.Value == Value);
}

public record DraftFieldOption(string Value, string Label);

public record CarPanelItemDto(string Key, string Label, CarPanelCondition? Condition);

public record CarPanelDiagramViewModel(
    IReadOnlyList<CarPanelItemDto> Panels,
    bool Editable = false)
{
    public int Completed => Panels.Count(panel => panel.Condition is not null);
}

/// <summary>
/// Açılır listede "Diğer"in değeri. Katalogda gerçekten "Diğer" adlı bir marka olduğu için
/// çakışmayacak bir işaret seçildi; sunucu bunu görünce yanındaki metin kutusunu okur.
/// </summary>
public static class DraftFields
{
    public const string Other = "__diger__";

    /// <summary>"Diğer" seçilince yazılan serbest değerin alan adı: <c>phone.brand.diger</c>.</summary>
    public static string OtherFieldName(string name) => $"{name}.diger";
}

/// <summary>
/// Telefon alanlarının açılır liste kaynağı — değerler kataloğun kendisinden gelir.
/// Model listesi markaya bağlıdır; eşleme sayfaya gömülür (il→ilçe ile aynı yöntem).
/// </summary>
public record PhoneCatalogDto(
    IReadOnlyList<string> Brands,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ModelsByBrand,
    IReadOnlyList<string> Colors,
    IReadOnlyList<int> Storages)
{
    public IReadOnlyList<string> ModelsFor(string? brand) =>
        brand is not null && ModelsByBrand.TryGetValue(brand, out var models) ? models : [];
}

public record CarCatalogDto(
    IReadOnlyList<string> Brands,
    IReadOnlyDictionary<string, IReadOnlyList<string>> SeriesByBrand,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> ModelsByBrandAndSeries,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>> TrimsByBrandSeriesAndModel)
{
    public IReadOnlyList<string> SeriesFor(string? brand) =>
        brand is not null && SeriesByBrand.TryGetValue(brand, out var series) ? series : [];

    public IReadOnlyList<string> ModelsFor(string? brand, string? series) =>
        brand is not null && series is not null
        && ModelsByBrandAndSeries.TryGetValue(brand, out var bySeries)
        && bySeries.TryGetValue(series, out var models)
            ? models
            : [];

    public IReadOnlyList<string> TrimsFor(string? brand, string? series, string? model) =>
        brand is not null && series is not null && model is not null
        && TrimsByBrandSeriesAndModel.TryGetValue(brand, out var bySeries)
        && bySeries.TryGetValue(series, out var byModel)
        && byModel.TryGetValue(model, out var trims)
            ? trims
            : [];
}

/// <summary>
/// Bilgisayar ilan formunun kategoriye göre daraltılmış seçenekleri. Masaüstü ve
/// dizüstünde marka/RAM/ekran; bileşenlerde tür/marka kullanılır. Değerler yayımlanmış
/// bilgisayar ilanlarından gelir, böylece ilan verme ile arama filtreleri aynı sözlüğü
/// konuşur.
/// </summary>
public record ComputerCatalogDto(
    IReadOnlyList<string> Brands,
    IReadOnlyList<int> RamOptions,
    IReadOnlyList<decimal> ScreenOptions,
    IReadOnlyList<DraftFieldOption> PartTypes);

public enum DraftFieldKind
{
    Text = 0,
    Number = 1,
    Select = 2,
    Checkbox = 3,
    CarPanel = 4
}

/// <summary>3. adımdaki il/ilçe listesi; ilçeler yalnızca mevcut ilanlarda görülenlerle sınırlı.</summary>
public record ProvinceDto(string Name, IReadOnlyList<string> Districts);
