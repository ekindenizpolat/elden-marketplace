using System.Text.Json;
using Elden.Web.Models;
using Elden.Web.Services.Erp;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// ERP fatura ve cari paketinin ekranlardaki karşılığına uyduğunu sabitler. Alan adları
/// ve sabitler ERP tarafıyla anlaşılmış sözleşme — sessizce değişirse fatura yanlış
/// kesilir ya da ERP paketi reddeder.
/// </summary>
public class ErpInvoiceBuilderTests
{
    private static readonly Guid ListingId = Guid.Parse("8f14e45f-ceea-467a-9575-2f0a1b2c3d4e");

    [Fact]
    public void Sabit_alanlar_siteden_cekilmez()
    {
        var payload = Build();
        var line = Assert.Single(payload.Lines);

        // Ekrandan alınan sabitler: işyeri, hareket kodu ve stok kartı.
        Assert.Equal("COMPANY-01", payload.BranchCode);
        Assert.Equal("SALES-INV", payload.MovementCode);
        Assert.Equal("SRV-01", line.ServiceCode);
        Assert.Equal("Araç İlan Yayın Hizmeti", line.ServiceName);
    }

    [Fact]
    public void Hizmet_satiri_bir_adet_gider()
    {
        var line = Assert.Single(Build().Lines);

        // Miktarsız satır ERP'de sıfır tutarlı fatura üretiyor.
        Assert.Equal("H", line.LineType);
        Assert.Equal("ADET", line.Unit);
        Assert.Equal(1m, line.Quantity);
        Assert.Equal(10, line.LineNumber);
    }

    [Fact]
    public void Kdv_tutar_degil_oran_olarak_gider()
    {
        var line = Assert.Single(Build().Lines);

        // Ekranda KDV kolonu oran istiyor: 0,20 değil 20.
        Assert.Equal(150m, line.UnitPrice);
        Assert.Equal(20m, line.VatRate);
    }

    [Fact]
    public void Fatura_cari_koduyla_kesilir()
    {
        var payload = Build();

        // Kimlik bilgisi faturada değil cari kartında durur.
        Assert.Equal("120 01 01 00062", payload.AccountCode);
        Assert.Equal("TRY", payload.Currency);
        Assert.Equal(1m, payload.ExchangeRate);
    }

    [Fact]
    public void Ek_ilan_hakki_kendi_stok_kartiyla_gider()
    {
        var order = NewOrder();
        var slot = order.Lines.Single();

        slot.Kind = ServiceKind.EkIlanHakki;
        slot.ListingId = null;
        slot.CategorySlug = "vasita";
        slot.DurationDays = 30;

        var line = Assert.Single(Builder().Build(order).Lines);

        Assert.Equal("SRV-02", line.ServiceCode);
        Assert.Equal("Ek İlan Hakkı", line.ServiceName);
        Assert.Equal("Web Ek İlan Hakkı: vasita (30 gün)", line.Description);
    }

    [Fact]
    public void Ilan_kimligi_fatura_aciklamasina_yazilir() =>
        Assert.Equal($"Web İlan Ref No: {ListingId}", Assert.Single(Build().Lines).Description);

    [Fact]
    public void Cari_karti_zorunlu_alanlarla_kurulur()
    {
        var account = Builder().BuildAccount(NewOrder(), "120 01 01 00062");

        Assert.Equal("120 01 01 00062", account.AccountCode);
        Assert.Equal("Örnek Otomotiv A.Ş.", account.LegalName);
        Assert.Equal("10000000146", account.TaxNumber);
        Assert.Equal("Beylikdüzü", account.TaxOffice);
        Assert.Equal("Müşteri Tedarikçi", account.AccountType);
        Assert.Equal("TÜRKİYE", account.Country);
        Assert.Equal("İstanbul", account.City);
        Assert.Equal("Kadıköy", account.District);
        Assert.Equal("COMPANY-01", account.CompanyCode);
    }

    [Fact]
    public void Cari_kodu_onek_ve_sira_numarasindan_kurulur() =>
        // "120 01 01 " + beş haneye tamamlanmış sıra numarası.
        Assert.Equal("120 01 01 00062", Builder().FormatAccountCode(62));

    [Fact]
    public void Json_alan_adlari_erp_karsiliklariyla_ayni()
    {
        var builder = Builder();
        using var document = JsonDocument.Parse(builder.Serialize(Build()));

        foreach (var field in new[]
                 { "HareketKodu", "Isyeri", "BelgeTarihi", "HesapKodu", "ParaBirimi", "Kur", "Satirlar" })
        {
            Assert.True(document.RootElement.TryGetProperty(field, out _), $"{field} alanı eksik");
        }

        var line = document.RootElement.GetProperty("Satirlar")[0];

        foreach (var field in new[]
                 { "SiraNo", "Tip", "StokKod", "StokAd", "Isyeri", "Birim", "Miktar", "BFiyat", "Kdv",
                   "Para", "Kur", "FaturaAciklamasi" })
        {
            Assert.True(line.TryGetProperty(field, out _), $"{field} alanı eksik");
        }

        // Depo ekranda boş bırakıldığı için gönderilmiyor.
        Assert.False(line.TryGetProperty("Depo", out _));
    }

    [Fact]
    public void Cari_json_alan_adlari_kart_ekraniyla_ayni()
    {
        var builder = Builder();
        using var document = JsonDocument.Parse(
            builder.Serialize(builder.BuildAccount(NewOrder(), "120 01 01 00062")));

        foreach (var field in new[]
                 { "CariKodu", "CariAdi", "CariTipi", "VknTckn", "VergiDairesi", "Ulke", "Il", "Ilce",
                   "Adres1", "FirmaKodu" })
        {
            Assert.True(document.RootElement.TryGetProperty(field, out _), $"{field} alanı eksik");
        }
    }

    [Fact]
    public void Sabitler_ayardan_degistirilebilir()
    {
        // Kodlar ERP tarafında tanımlı; değişiklik dağıtım gerektirmesin.
        var options = Options.Create(new ErpOptions { ServiceCode = "HZM-9", BranchCode = "FİRMA63" });
        var payload = new ErpInvoiceBuilder(options).Build(NewOrder());

        Assert.Equal("HZM-9", Assert.Single(payload.Lines).ServiceCode);
        Assert.Equal("FİRMA63", payload.BranchCode);
    }

    private static ErpInvoiceBuilder Builder() => new(Options.Create(new ErpOptions()));

    private static ErpInvoicePayload Build() => Builder().Build(NewOrder());

    private static Order NewOrder() => new()
    {
        IdempotencyKey = "test",
        TaxNumber = "10000000146",
        LegalName = "Örnek Otomotiv A.Ş.",
        TaxOffice = "Beylikdüzü",
        Address = "Atatürk Cad. No 5",
        City = "İstanbul",
        District = "Kadıköy",
        ErpAccountCode = "120 01 01 00062",
        PaidAt = new DateTime(2026, 8, 8, 12, 0, 0, DateTimeKind.Utc),
        Lines =
        [
            new OrderLine
            {
                ListingId = ListingId,
                ProductName = "Öne çıkarma · 7 gün",
                UnitPrice = 150m,
                VatRate = 0.20m,
                VatAmount = 30m,
                LineTotal = 180m
            }
        ]
    };
}
