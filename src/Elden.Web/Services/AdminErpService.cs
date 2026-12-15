using Elden.Web.Data;
using Elden.Web.Models;
using Elden.Web.Services.Erp;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services;

/// <summary>
/// Yönetim panelinin ERP ekranı: ucun ayarları, bekleyen fatura kuyruğu, açılmış cari
/// kartları ve gönderilen paketin biçimi.
///
/// Ekran <b>denemek için</b> var. ERP'nin adresi ve kimlik doğrulaması elimizde
/// olmadığı için gerçek istemci yazılmadı (<see cref="LoggingErpClient"/>); akışın doğru
/// çalıştığını görmenin tek yolu gönderilecek paketi ve kuyruğun durumunu okuyabilmek.
/// Uç bağlandığında ekran aynı kalır, veriler gerçek olur.
/// </summary>
public class AdminErpService(
    EldenDbContext db,
    ErpQueue queue,
    IErpClient client,
    ErpInvoiceBuilder builder,
    IOptions<ErpOptions> options)
{
    /// <summary>Kuyruk ve cari listelerinde gösterilen satır sayısı.</summary>
    private const int ListSize = 50;

    private readonly ErpOptions _options = options.Value;

    public async Task<AdminErpStatusViewModel> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var withPayload = db.Orders.AsNoTracking()
            .Where(order => order.Status == OrderStatus.Odendi && order.ErpPayloadJson != null);

        var pending = withPayload.Where(order => order.ErpSentAt == null);

        return new AdminErpStatusViewModel(
            client.GetType().Name,
            client.IsAvailable,
            _options.SimulateSuccess,
            await pending.CountAsync(cancellationToken),
            await withPayload.CountAsync(order => order.ErpSentAt != null, cancellationToken),
            await db.ErpAccounts.CountAsync(account => account.SentAt == null, cancellationToken),
            await db.ErpAccounts.CountAsync(cancellationToken),
            await pending.MinAsync(order => (DateTime?)order.CreatedAt, cancellationToken));
    }

    public async Task<AdminErpViewModel> GetAsync(CancellationToken cancellationToken = default)
    {
        var sample = SampleOrder();

        return new AdminErpViewModel(
            await GetStatusAsync(cancellationToken),
            Settings(),
            await QueueAsync(cancellationToken),
            await AccountsAsync(cancellationToken),
            builder.SerializePretty(builder.BuildAccount(sample, sample.ErpAccountCode!)),
            builder.SerializePretty(builder.Build(sample)));
    }

    /// <summary>
    /// Kuyruğu elle işletir. Arka plan işi 15 dakikada bir çalışıyor; denerken o kadar
    /// beklemek akışı takip edilemez hâle getiriyordu.
    /// </summary>
    public Task<ErpDispatchResult> DispatchAsync(
        Guid? orderId = null, CancellationToken cancellationToken = default) =>
        queue.DispatchAsync(orderId, cancellationToken);

    /// <summary>
    /// Gönderilecek sabitler. Değerler ayardan okunur (<c>appsettings.json</c> → <c>Erp</c>);
    /// ERP tarafında bir kod değişirse dağıtım değil ayar değişir.
    /// </summary>
    private IReadOnlyList<AdminErpFieldViewModel> Settings() =>
    [
        new("Erp:MovementCode", "Hareket Kodu — satış faturası hareketi", _options.MovementCode),
        new("Erp:BranchCode", "İşyeri Kodu", _options.BranchCode),
        new("Erp:CompanyCode", "Firma Kodu (cari kartı)", _options.CompanyCode),
        new("Erp:ServiceCode", "Stok Kod — öne çıkarma", _options.ServiceCode),
        new("Erp:ServiceName", "Stok Ad — öne çıkarma", _options.ServiceName),
        new("Erp:SlotServiceCode", "Stok Kod — ek ilan hakkı", _options.SlotServiceCode),
        new("Erp:SlotServiceName", "Stok Ad — ek ilan hakkı", _options.SlotServiceName),
        new("Erp:LineType", "Satır tipi (H: hizmet)", _options.LineType),
        new("Erp:Unit", "Birim — miktar daima 1", _options.Unit),
        new("Erp:Currency", "Para birimi", _options.Currency),
        new("Erp:ExchangeRate", "Kur", _options.ExchangeRate.ToString("0.####")),
        new("Erp:AccountCodePrefix", "Cari kodu öneki", $"\"{_options.AccountCodePrefix}\""),
        new("Erp:AccountCodeDigits", "Sıra numarası hane sayısı", _options.AccountCodeDigits.ToString()),
        new("Erp:AccountType", "Cari Tipi", _options.AccountType),
        new("Erp:Country", "Ülke", _options.Country),
        new("Erp:ReferenceFormat", "Fatura açıklaması — öne çıkarma", _options.ReferenceFormat),
        new("Erp:SlotReferenceFormat", "Fatura açıklaması — ek ilan hakkı", _options.SlotReferenceFormat),
        new("Erp:LineNumberStep", "Sıra numarası adımı", _options.LineNumberStep.ToString()),
        new("Erp:SimulateSuccess", "Benzetim — gönderilmeden 'gönderildi' sayılır",
            _options.SimulateSuccess ? "true (yalnızca test)" : "false")
    ];

    private async Task<IReadOnlyList<AdminErpQueueRow>> QueueAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Orders
            .AsNoTracking()
            .Where(order => order.ErpPayloadJson != null)
            // Bekleyenler önce: ekranın işi kuyruğu göstermek, geçmişi değil.
            .OrderBy(order => order.ErpSentAt == null ? 0 : 1)
            .ThenByDescending(order => order.CreatedAt)
            .Take(ListSize)
            .Select(order => new
            {
                order.Id,
                order.LegalName,
                order.TaxNumber,
                order.ErpAccountCode,
                order.CreatedAt,
                order.ErpSentAt,
                order.Total,
                order.ErpPayloadJson
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new AdminErpQueueRow(
            row.Id,
            "SP-" + row.Id.ToString("N")[..8].ToUpperInvariant(),
            row.LegalName,
            row.TaxNumber,
            row.ErpAccountCode,
            row.CreatedAt,
            row.ErpSentAt,
            row.Total,
            row.ErpPayloadJson is null ? null : ErpInvoiceBuilder.Pretty(row.ErpPayloadJson)))];
    }

    private async Task<IReadOnlyList<AdminErpAccountRow>> AccountsAsync(CancellationToken cancellationToken) =>
        await db.ErpAccounts
            .AsNoTracking()
            .OrderBy(account => account.SentAt == null ? 0 : 1)
            .ThenByDescending(account => account.CreatedAt)
            .Take(ListSize)
            .Select(account => new AdminErpAccountRow(
                account.AccountCode,
                account.LegalName,
                account.TaxNumber,
                account.CreatedAt,
                account.SentAt))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Örnek sipariş kimliği. Sabit: her yenilemede değişen bir numara, paketi gerçek bir
    /// kayıt sanmaya davet ederdi.
    /// </summary>
    private static readonly Guid SampleId = new("00000000-0000-0000-0000-00000000ded1");

    private static readonly Guid SampleListingId = new("00000000-0000-0000-0000-00000000117a");

    /// <summary>
    /// Sözleşme örneği. Gerçek bir siparişten üretilmez: paketin biçimi hiç satış olmadan da
    /// görünmeli ve bu ekranı açan herkes başkasının TCKN'sine bakmamalı. Numaralar uydurma.
    ///
    /// İki satır taşır — biri öne çıkarma, biri ek ilan hakkı: ikisi ayrı stok koduyla
    /// gidiyor, tek satırlık örnekte bu fark görünmezdi.
    /// </summary>
    private Order SampleOrder()
    {
        var now = DateTime.UtcNow;

        var order = new Order
        {
            Id = SampleId,
            UserId = Guid.Empty,
            IdempotencyKey = "ornek",
            Status = OrderStatus.Odendi,
            CreatedAt = now,
            PaidAt = now,
            BillingKind = BillingKind.Kurumsal,
            TaxNumber = "1234567890",
            LegalName = "ÖRNEK TİCARET A.Ş.",
            TaxOffice = "ÇANKAYA",
            Address = "Örnek Mah. Deneme Cad. No: 1",
            City = "Ankara",
            District = "Çankaya",
            ErpAccountCode = builder.FormatAccountCode(1)
        };

        // Satır kimlikleri verilmedi: paket yalnızca biçim örneği, hiçbir yere kaydedilmiyor.
        order.Lines.Add(new OrderLine
        {
            OrderId = order.Id,
            ProductName = "Öne çıkarma · 7 gün",
            Kind = ServiceKind.OneCikarma,
            DurationDays = 7,
            ListingId = SampleListingId,
            UnitPrice = 150m,
            VatRate = 0.20m,
            VatAmount = 30m,
            LineTotal = 180m
        });

        order.Lines.Add(new OrderLine
        {
            OrderId = order.Id,
            ProductName = $"Ek ilan hakkı · {ListingAllowance.DefaultDays} gün",
            Kind = ServiceKind.EkIlanHakki,
            DurationDays = ListingAllowance.DefaultDays,
            CategorySlug = "vasita",
            UnitPrice = 100m,
            VatRate = 0.20m,
            VatAmount = 20m,
            LineTotal = 120m
        });

        order.Subtotal = order.Lines.Sum(line => line.UnitPrice);
        order.VatTotal = order.Lines.Sum(line => line.VatAmount);
        order.Total = order.Subtotal + order.VatTotal;

        return order;
    }
}
