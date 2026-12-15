namespace Elden.Web.ViewModels;

/// <summary>1f'in üç adımı da bu modeli kullanır; adım numarası göstergeyi sürer.</summary>
public class DraftStepViewModel
{
    public int Step { get; set; } = 1;
    public required ListingDraftDto Draft { get; set; }

    /// <summary>Dolu ise akış yayındaki bu ilanı düzenliyor; adım adresleri ?ilan= taşır.</summary>
    public Guid? EditingId { get; set; }

    public bool IsEditing => EditingId is not null;

    /// <summary>
    /// Dolu ise yayın kota yüzünden reddedildi; fiyat adımı ek ilan hakkı ekranına
    /// bir çıkış gösterir. Boş bırakılırsa uyarı da çıkmaz.
    /// </summary>
    public CategoryQuotaDto? QuotaBlock { get; set; }

    public IReadOnlyList<CategoryOption> Categories { get; set; } = [];

    /// <summary>Kategori seçiminde slug → kimlik dönüşümü için.</summary>
    public IReadOnlyDictionary<string, Guid> CategoryIds { get; set; } = new Dictionary<string, Guid>();

    /// <summary>3. adımdaki il/ilçe listeleri; ilçe seçimi ile ile süzülür.</summary>
    public IReadOnlyList<ProvinceDto> Provinces { get; set; } = [];

    /// <summary>
    /// Telefon kategorisinde marka → model eşlemesi. Sayfaya gömülür; marka değişince
    /// model listesi ek istek olmadan yeniden kurulur (il→ilçe ile aynı yöntem).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PhoneModels { get; set; } =
        new Dictionary<string, IReadOnlyList<string>>();

    public IReadOnlyDictionary<string, IReadOnlyList<string>> CarSeries { get; set; } =
        new Dictionary<string, IReadOnlyList<string>>();

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> CarModels { get; set; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>();

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>> CarTrims { get; set; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>>();
}
