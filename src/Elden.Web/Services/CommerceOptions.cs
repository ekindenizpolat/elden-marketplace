namespace Elden.Web.Services;

/// <summary>
/// Satın alınan süreli hizmetlerin ayarı (öne çıkarma paketleri, ek ilan hakkı).
/// </summary>
public class CommerceOptions
{
    public const string Section = "Commerce";

    /// <summary>
    /// <b>Yalnızca test için.</b> Dolu ve sıfırdan büyükse satın alınan her süreli hizmet,
    /// ürünün gün sayısı yerine bu kadar dakika sürer — sürenin dolmasını beklemek için
    /// günlerce oturmak gerekmesin.
    ///
    /// Üretimde boş bırakılır; açıksa uygulama açılışta uyarı basar. Ürün adları
    /// ("Öne çıkarma · 7 gün") değişmez, o yüzden test ekranlarında ayrıca not gösterilir.
    /// </summary>
    public int? TestDurationMinutes { get; set; }

    /// <summary>Test süresi devrede mi?</summary>
    public bool UsesTestDuration => TestDurationMinutes is > 0;

    /// <summary>Bir hizmetin gerçekte ne kadar süreceği.</summary>
    public TimeSpan Duration(int durationDays) =>
        TestDurationMinutes is { } minutes and > 0
            ? TimeSpan.FromMinutes(minutes)
            : TimeSpan.FromDays(durationDays);
}
