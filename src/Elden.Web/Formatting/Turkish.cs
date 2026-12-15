using System.Globalization;
using Elden.Web.Models;

namespace Elden.Web.Formatting;

/// <summary>
/// Arayüz biçimleri: para tr-TR, zaman göreli, mesafe virgüllü. Enum'ların ekranda
/// görünen karşılıkları da burada — view'lar ve künye üreteci aynı metni kullanır.
/// </summary>
public static class Turkish
{
    private static readonly CultureInfo Culture = new("tr-TR");

    /// <summary>"2.450 TL" — kuruş gösterilmez.</summary>
    public static string Money(decimal amount) => amount.ToString("N0", Culture) + " TL";

    /// <summary>
    /// "180,00 TL" — kuruşlu. İlan fiyatı yuvarlanabilir ama fatura tutarı yuvarlanamaz:
    /// KDV kuruş üretir ve yönetim ekranındaki toplam faturayla tutmak zorunda.
    /// </summary>
    public static string MoneyExact(decimal amount) => amount.ToString("N2", Culture) + " TL";

    /// <summary>Yüzde: "%12,5" — sıfır kuruşta ondalık basılmaz.</summary>
    public static string Percent(decimal value) => "%" + value.ToString("0.##", Culture);

    /// <summary>"1,2 km".</summary>
    public static string Distance(double kilometres) => kilometres.ToString("0.#", Culture) + " km";

    public static string Number(int value) => value.ToString("N0", Culture);

    /// <summary>Tarih UTC saklanır, kullanıcıya göreli gösterilir: "2 sa önce", "dün", "3 gün önce".</summary>
    public static string RelativeTime(DateTime utc)
    {
        var span = DateTime.UtcNow - utc;

        if (span.TotalMinutes < 1)
        {
            return "az önce";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes} dk önce";
        }

        if (span.TotalHours < 24)
        {
            return $"{(int)span.TotalHours} sa önce";
        }

        if (span.TotalDays < 2)
        {
            return "dün";
        }

        if (span.TotalDays < 7)
        {
            return $"{(int)span.TotalDays} gün önce";
        }

        if (span.TotalDays < 30)
        {
            return $"{(int)(span.TotalDays / 7)} hafta önce";
        }

        if (span.TotalDays < 365)
        {
            return $"{(int)(span.TotalDays / 30)} ay önce";
        }

        return utc.ToLocalTime().ToString("d MMMM yyyy", Culture);
    }

    /// <summary>
    /// Gelecekteki bir tarihe kalan süre: "3 gün kaldı", "5 sa kaldı".
    /// <see cref="RelativeTime"/> yalnızca geriye bakar (<c>UtcNow - utc</c>); gelecek bir
    /// tarih verilirse fark negatif çıkar ve "az önce" döner. Süreli hizmetlerin bitişi
    /// bu yüzden ayrı biçimlenir.
    /// </summary>
    public static string TimeRemaining(DateTime utc)
    {
        var span = utc - DateTime.UtcNow;

        if (span.TotalMinutes < 1)
        {
            return "bitti";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes} dk kaldı";
        }

        if (span.TotalHours < 24)
        {
            return $"{(int)span.TotalHours} sa kaldı";
        }

        return $"{(int)span.TotalDays} gün kaldı";
    }

    /// <summary>Üyelik satırı: "2021'den beri üye".</summary>
    public static string MemberSince(DateTime utc) => $"{utc.Year}'den beri üye";

    /// <summary>1024 GB yerine "1 TB" — filtre çipi ve künye aynı biçimi kullanır.</summary>
    public static string Storage(int gigabytes) =>
        gigabytes >= 1024 ? $"{gigabytes / 1024} TB" : $"{gigabytes} GB";

    public static string Condition(ListingCondition condition) => condition switch
    {
        ListingCondition.Sifir => "Sıfır",
        ListingCondition.SifirAyarinda => "Sıfır ayarında",
        ListingCondition.AzKullanilmis => "Az kullanılmış",
        ListingCondition.IyiDurumda => "İyi durumda",
        ListingCondition.IkinciEl => "İkinci el",
        _ => "Yıpranmış"
    };

    /// <summary>İlanın yayın durumu — hem satıcıya hem yönetim paneline aynı sözcükler.</summary>
    public static string Status(ListingStatus status) => status switch
    {
        ListingStatus.Taslak => "Taslak",
        ListingStatus.Yayinda => "Yayında",
        ListingStatus.Satildi => "Satıldı",
        ListingStatus.SuresiDoldu => "Süresi doldu",
        _ => "Kaldırıldı"
    };

    public static string Reason(ReportReason reason) => reason switch
    {
        ReportReason.Dolandiricilik => "Dolandırıcılık şüphesi",
        ReportReason.YanlisBilgi => "Yanlış ya da yanıltıcı bilgi",
        ReportReason.UygunsuzIcerik => "Uygunsuz içerik",
        ReportReason.Spam => "Spam / tekrar eden ilan",
        ReportReason.YasakliUrun => "Satışı yasak ürün",
        ReportReason.Taciz => "Taciz veya hakaret",
        _ => "Diğer"
    };

    public static string ReportState(ReportStatus status) => status switch
    {
        ReportStatus.Acik => "Açık",
        ReportStatus.Inceleniyor => "İnceleniyor",
        ReportStatus.IslemYapildi => "İşlem yapıldı",
        _ => "Reddedildi"
    };

    public static string Topic(TicketTopic topic) => topic switch
    {
        TicketTopic.Hesap => "Hesap",
        TicketTopic.Ilan => "İlan",
        TicketTopic.Odeme => "Ödeme ve fatura",
        TicketTopic.Guvenlik => "Güvenlik",
        _ => "Diğer"
    };

    public static string TicketState(TicketStatus status) => status switch
    {
        TicketStatus.Acik => "Yanıt bekliyor",
        TicketStatus.Yanitlandi => "Yanıtlandı",
        _ => "Kapalı"
    };

    public static string ModerationAction(ModerationActionKind kind) => kind switch
    {
        ModerationActionKind.IlanKaldirildi => "İlan kaldırıldı",
        ModerationActionKind.IlanGeriAlindi => "İlan geri alındı",
        ModerationActionKind.KullaniciAskiyaAlindi => "Hesap askıya alındı",
        ModerationActionKind.AskiKaldirildi => "Askı kaldırıldı",
        ModerationActionKind.SikayetSonuclandi => "Şikayet sonuçlandı",
        ModerationActionKind.DestekYaniti => "Destek yanıtı",
        _ => "Kullanıcıya mesaj"
    };

    /// <summary>Askının kalan süresi ya da süresizliği — tek satırda okunur.</summary>
    public static string BanDuration(DateTime? expiresAt, DateTime utcNow) =>
        expiresAt is null
            ? "süresiz"
            : expiresAt.Value <= utcNow
                ? "süresi doldu"
                : TimeRemaining(expiresAt.Value);

    /// <summary>Satılan hizmetin adı: "Öne çıkarma", "Ek ilan hakkı".</summary>
    public static string Service(ServiceKind kind) =>
        kind == ServiceKind.EkIlanHakki ? "Ek ilan hakkı" : "Öne çıkarma";

    public static string Delivery(DeliveryOption delivery) => delivery switch
    {
        DeliveryOption.Elden => "Elden",
        DeliveryOption.Kargo => "Kargo",
        _ => "Elden / kargo"
    };

    public static string Drivetrain(DrivetrainType drivetrain) => drivetrain switch
    {
        DrivetrainType.OndenCekis => "Önden çekiş",
        DrivetrainType.ArkadanItis => "Arkadan itiş",
        DrivetrainType.DortCeker => "4 çeker",
        _ => "Diğer"
    };

    /// <summary>Araçta LPG varsa yakıt tek satırda "Benzin &amp; LPG" olarak gösterilir.</summary>
    public static string Fuel(FuelType fuel, bool hasLpg = false) =>
        fuel == FuelType.Benzin && hasLpg ? "Benzin & LPG" : fuel.ToString();

    public static string Warranty(PhoneWarrantyType warranty) => warranty switch
    {
        PhoneWarrantyType.Distributor => "Distribütör garantili",
        PhoneWarrantyType.Ithalatci => "İthalatçı garantili",
        _ => "Garantisiz"
    };

    /// <summary>Sohbet listesi zaman etiketi (1h): bugün "14:02", dün "dün", hafta içinde "Sal", sonrası "3 Ağu".</summary>
    public static string ChatTime(DateTime utc)
    {
        var local = utc.ToLocalTime();
        var today = DateTime.Now.Date;

        if (local.Date == today)
        {
            return local.ToString("HH:mm", Culture);
        }

        if (local.Date == today.AddDays(-1))
        {
            return "dün";
        }

        if (local.Date > today.AddDays(-7))
        {
            return Culture.DateTimeFormat.GetAbbreviatedDayName(local.DayOfWeek);
        }

        return local.ToString("d MMM", Culture);
    }
}
