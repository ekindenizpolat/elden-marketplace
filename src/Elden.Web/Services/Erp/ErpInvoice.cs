using System.Text.Json;
using System.Text.Json.Serialization;
using Elden.Web.Models;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services.Erp;

/// <summary>
/// ERP'ye gönderilen sabitler. "Siteden çekilmeyecek, sabit gönderilecek" denen
/// alanlar — ama koda gömmek yerine ayara alındı: kodlar ERP tarafından tanımlandığı
/// için değişiklik dağıtım gerektirmesin.
///
/// Örnek değerler; gerçek kodlar ERP tarafında tanımlanır: fatura girişinde İşyeri <c>COMPANY-01</c>, Hareket
/// Kodu <c>SALES-INV</c>, stok kartı <c>SRV-01</c>. Depo alanı ekranda
/// boş bırakıldığı için gönderilmiyor.
/// </summary>
public class ErpOptions
{
    public const string Section = "Erp";

    /// <summary>Stok Kod — hizmet kodu. İlan bilgisinden türetilmez.</summary>
    public string ServiceCode { get; set; } = "SRV-01";

    /// <summary>Stok Ad — sabit hizmet başlığı; ilan başlığı ya da yapay zekâ metni değil.</summary>
    public string ServiceName { get; set; } = "Araç İlan Yayın Hizmeti";

    /// <summary>
    /// Ek ilan hakkının Stok Kodu. Yayın hizmetinden ayrı bir kalem: satılan şey ilanın
    /// yayını değil, bir ilan daha açma hakkı — faturada aynı stokla görünmemeli.
    /// </summary>
    public string SlotServiceCode { get; set; } = "SRV-02";

    /// <summary>Ek ilan hakkı satırının Stok Adı.</summary>
    public string SlotServiceName { get; set; } = "Ek İlan Hakkı";

    /// <summary>İşyeri Kodu.</summary>
    public string BranchCode { get; set; } = "COMPANY-01";

    /// <summary>Hareket Kodu — satış faturası hareketi.</summary>
    public string MovementCode { get; set; } = "SALES-INV";

    /// <summary>Satır tipi: hizmet.</summary>
    public string LineType { get; set; } = "H";

    /// <summary>Birim. Hizmet kalemi adetle geçer; miktar daima 1.</summary>
    public string Unit { get; set; } = "ADET";

    /// <summary>Para birimi ve kuru. Platform yalnızca TRY tahsil ediyor.</summary>
    public string Currency { get; set; } = "TRY";
    public decimal ExchangeRate { get; set; } = 1m;

    // — cari kartı —

    /// <summary>
    /// Cari kodunun sabit öneki. Kodu ERP değil biz üretiyoruz: önek + veritabanı
    /// dizisinden gelen sıra numarası ("120 01 01 " + 00062).
    /// </summary>
    public string AccountCodePrefix { get; set; } = "120 01 01 ";

    /// <summary>Sıra numarasının kaç haneye tamamlanacağı.</summary>
    public int AccountCodeDigits { get; set; } = 5;

    /// <summary>Cari Tipi.</summary>
    public string AccountType { get; set; } = "Müşteri Tedarikçi";

    /// <summary>Ülke — kart ekranında zorunlu; platform yalnızca Türkiye'de çalışıyor.</summary>
    public string Country { get; set; } = "TÜRKİYE";

    /// <summary>Cari kartın bağlanacağı firma kodu.</summary>
    public string CompanyCode { get; set; } = "COMPANY-01";

    // — açıklamalar —

    /// <summary>Fatura açıklamasının biçimi; <c>{0}</c> ilan kimliğidir.</summary>
    public string ReferenceFormat { get; set; } = "Web İlan Ref No: {0}";

    /// <summary>
    /// Ek ilan hakkı satırının açıklaması; <c>{0}</c> kategori dalı, <c>{1}</c> hakkın
    /// gün sayısıdır. Hak satın alınırken ortada ilan olmadığı için ayrı biçim gerekti.
    /// </summary>
    public string SlotReferenceFormat { get; set; } = "Web Ek İlan Hakkı: {0} ({1} gün)";

    /// <summary>Sıra numarası bu değerle başlar ve bu kadar artar (ekranda 10 görünüyor).</summary>
    public int LineNumberStep { get; set; } = 10;

    /// <summary>
    /// <b>Yalnızca test için.</b> Gerçek uç bağlanana kadar akışın sonunu görmenin yolu yok:
    /// kart açılamadığı için fatura hiç gönderilmiyor, sipariş sonsuza kadar kuyrukta
    /// bekliyor. Bu anahtar açıkken günlükleyen istemci "başardım" der; böylece cari
    /// açılmış, fatura gönderilmiş olarak işaretlenir ve akışın tamamı denenebilir.
    ///
    /// Üretimde <b>kapalı</b> olmalı — açık kalırsa gönderilmemiş faturalar gönderilmiş
    /// görünür ve kuyruk sessizce boşalır. Açıkken uygulama açılışta uyarı basar.
    /// </summary>
    public bool SimulateSuccess { get; set; }
}

/// <summary>
/// Cari kartı. Fatura kimlik bilgisi taşımaz — <see cref="ErpInvoicePayload.AccountCode"/>
/// ile bu karta bağlanır. Alan adları ERP ekranındaki karşılıklarıyla eşleşir.
/// </summary>
public record ErpAccountPayload(
    [property: JsonPropertyName("CariKodu")] string AccountCode,
    [property: JsonPropertyName("CariAdi")] string LegalName,
    [property: JsonPropertyName("CariTipi")] string AccountType,
    [property: JsonPropertyName("VknTckn")] string TaxNumber,
    [property: JsonPropertyName("VergiDairesi")] string? TaxOffice,
    [property: JsonPropertyName("Ulke")] string Country,
    [property: JsonPropertyName("Il")] string City,
    [property: JsonPropertyName("Ilce")] string? District,
    [property: JsonPropertyName("Adres1")] string Address,
    [property: JsonPropertyName("FirmaKodu")] string CompanyCode);

/// <summary>
/// Fatura satırı. <c>BFiyat</c> KDV <b>hariç</b> birim fiyattır; <c>Kdv</c> ise tutar
/// değil <b>orandır</b> (20) — ERP tutarı miktar ve orandan kendisi hesaplıyor.
/// </summary>
public record ErpInvoiceLine(
    [property: JsonPropertyName("SiraNo")] int LineNumber,
    [property: JsonPropertyName("Tip")] string LineType,
    [property: JsonPropertyName("StokKod")] string ServiceCode,
    [property: JsonPropertyName("StokAd")] string ServiceName,
    [property: JsonPropertyName("Isyeri")] string BranchCode,
    [property: JsonPropertyName("Birim")] string Unit,
    [property: JsonPropertyName("Miktar")] decimal Quantity,
    [property: JsonPropertyName("BFiyat")] decimal UnitPrice,
    [property: JsonPropertyName("Kdv")] decimal VatRate,
    [property: JsonPropertyName("Para")] string Currency,
    [property: JsonPropertyName("Kur")] decimal ExchangeRate,
    [property: JsonPropertyName("FaturaAciklamasi")] string Description);

/// <param name="IntegrationCode">
/// C.Entegrasyon Kodu. Ekranda zorunlu değil ama sipariş kimliğimizi taşıyor: aynı
/// fatura iki kez gönderilirse ERP tarafında da yakalanabilsin.
/// </param>
public record ErpInvoicePayload(
    [property: JsonPropertyName("HareketKodu")] string MovementCode,
    [property: JsonPropertyName("Isyeri")] string BranchCode,
    [property: JsonPropertyName("BelgeTarihi")] DateTime DocumentDate,
    [property: JsonPropertyName("HesapKodu")] string AccountCode,
    [property: JsonPropertyName("ParaBirimi")] string Currency,
    [property: JsonPropertyName("Kur")] decimal ExchangeRate,
    [property: JsonPropertyName("CEntegrasyonKodu")] Guid IntegrationCode,
    [property: JsonPropertyName("Satirlar")] IReadOnlyList<ErpInvoiceLine> Lines);

/// <summary>
/// Siparişi ERP fatura paketine, fatura kimliğini de cari kartına çevirir. Ayrı sınıf:
/// eşleme kuralları ERP tarafından geliyor, sipariş akışından bağımsız değişir.
/// </summary>
public class ErpInvoiceBuilder(IOptions<ErpOptions> options)
{
    private readonly ErpOptions _options = options.Value;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Aynı paket, gözle okunacak biçimde — yalnızca yönetim panelinde kullanılır.</summary>
    private static readonly JsonSerializerOptions Readable = new(Json) { WriteIndented = true };

    /// <summary>Cari kodunu biçimlendirir: önek + sıfırla doldurulmuş sıra numarası.</summary>
    public string FormatAccountCode(int sequence) =>
        _options.AccountCodePrefix + sequence.ToString(new string('0', _options.AccountCodeDigits));

    /// <summary>
    /// Cari kartı paketi. Kimlik bilgisi siparişin kendi kopyasından okunur — kart
    /// açıldıktan sonra kullanıcı profilini değiştirse de fatura o günkü bilgiyle uyumlu kalır.
    /// </summary>
    public ErpAccountPayload BuildAccount(Order order, string accountCode) => new(
        accountCode,
        order.LegalName,
        _options.AccountType,
        order.TaxNumber,
        order.TaxOffice,
        _options.Country,
        order.City,
        order.District,
        order.Address,
        _options.CompanyCode);

    public ErpInvoicePayload Build(Order order) => new(
        _options.MovementCode,
        _options.BranchCode,
        order.PaidAt ?? order.CreatedAt,
        // Cari sipariş anında çözülür; boş kalması yalnızca göç öncesi eski siparişlerde olur.
        order.ErpAccountCode ?? "",
        _options.Currency,
        _options.ExchangeRate,
        order.Id,
        [.. order.Lines.Select((line, index) => BuildLine(line, index))]);

    /// <summary>
    /// Bir sipariş satırının fatura karşılığı. Ek ilan hakkı kendi stok kodu ve adıyla
    /// gider: ilana bağlı bir yayın hizmeti değil, süreli bir haktır.
    /// </summary>
    private ErpInvoiceLine BuildLine(OrderLine line, int index)
    {
        var slot = line.Kind == ServiceKind.EkIlanHakki;

        return new ErpInvoiceLine(
            (index + 1) * _options.LineNumberStep,
            _options.LineType,
            slot ? _options.SlotServiceCode : _options.ServiceCode,
            slot ? _options.SlotServiceName : _options.ServiceName,
            _options.BranchCode,
            _options.Unit,
            // Hizmet kalemi tek satırda bir adet; miktarsız satır ERP'de sıfır tutar üretir.
            1m,
            line.UnitPrice,
            decimal.Round(line.VatRate * 100m, 2),
            _options.Currency,
            _options.ExchangeRate,
            slot
                ? string.Format(_options.SlotReferenceFormat, line.CategorySlug ?? "-", line.DurationDays)
                : string.Format(_options.ReferenceFormat, line.ListingId));
    }

    public string Serialize(ErpInvoicePayload payload) => JsonSerializer.Serialize(payload, Json);

    public string Serialize(ErpAccountPayload payload) => JsonSerializer.Serialize(payload, Json);

    /// <summary>
    /// Okunur biçim. Gönderilen paket tek satırdır — yerden kazanır ama gözle
    /// karşılaştırılamaz; yönetim panelinde sözleşme bu biçimde gösterilir.
    /// </summary>
    public static string Pretty(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            return JsonSerializer.Serialize(document, Readable);
        }
        catch (JsonException)
        {
            // Bozuk paketi gizlemek işe yaramaz: ekranda olduğu gibi görünsün.
            return json;
        }
    }

    public string SerializePretty(ErpInvoicePayload payload) =>
        JsonSerializer.Serialize(payload, Readable);

    public string SerializePretty(ErpAccountPayload payload) =>
        JsonSerializer.Serialize(payload, Readable);
}

/// <summary>
/// ERP'ye gönderim ucu. ERP'nin adresi, kimlik doğrulaması ve gövde biçimi elimizde
/// olmadığı için gerçek istemci yazılmadı; sözleşme hazır, uygulaması tek sınıf.
///
/// Sıra bağlayıcıdır: fatura kesilmeden önce cari kartın açık olması gerekir.
/// </summary>
public interface IErpClient
{
    /// <summary>
    /// Bu vergi/kimlik numarasına ait cari var mı? Varsa kodu döner. Sorgu
    /// <b>yapılamadıysa</b> (uç erişilemez) null döner — "yok" ile "bilmiyorum" ayrımını
    /// çağıran taraf <see cref="IsAvailable"/> ile yapar.
    /// </summary>
    Task<string?> FindAccountAsync(string taxNumber, CancellationToken cancellationToken = default);

    /// <summary>Cari kartı açar.</summary>
    Task<bool> CreateAccountAsync(ErpAccountPayload account, CancellationToken cancellationToken = default);

    Task<bool> SendInvoiceAsync(ErpInvoicePayload payload, CancellationToken cancellationToken = default);

    /// <summary>Uç bağlı mı? Bağlı değilken cari sorgusunun sonucu "yok" sayılmamalı.</summary>
    bool IsAvailable { get; }
}

/// <summary>
/// Şimdilik gönderim yok: paket siparişte saklanır, buraya da günlüğe yazılır.
/// Gerçek istemci gelene kadar hiçbir fatura kaybolmaz — <c>orders.ErpPayloadJson</c>
/// dolu ve <c>ErpSentAt</c> boş olan siparişler bekleyen kuyruk demektir.
/// </summary>
public class LoggingErpClient(
    ErpInvoiceBuilder builder, IOptions<ErpOptions> options, ILogger<LoggingErpClient> logger) : IErpClient
{
    private readonly ErpOptions _options = options.Value;

    /// <summary>Benzetim açıkken "bağlı" sayılır: cari sorgusunun boş dönmesi gerçek cevaptır.</summary>
    public bool IsAvailable => _options.SimulateSuccess;

    private string Suffix => _options.SimulateSuccess ? "benzetim" : "uç bağlı değil";

    public Task<string?> FindAccountAsync(string taxNumber, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("[ERP] Cari sorgusu ({Mode}) — {TaxNumber}", Suffix, taxNumber);

        // Benzetimde de "yok" denir; böylece kart açma adımı gerçekten çalıştırılır.
        return Task.FromResult<string?>(null);
    }

    public Task<bool> CreateAccountAsync(
        ErpAccountPayload account, CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "[ERP] Cari kartı hazır ({Mode}) — {AccountCode}: {Payload}",
            Suffix, account.AccountCode, builder.Serialize(account));

        return Task.FromResult(_options.SimulateSuccess);
    }

    public Task<bool> SendInvoiceAsync(
        ErpInvoicePayload payload, CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "[ERP] Fatura paketi hazır ({Mode}) — sipariş {OrderId}: {Payload}",
            Suffix, payload.IntegrationCode, builder.Serialize(payload));

        return Task.FromResult(_options.SimulateSuccess);
    }
}
