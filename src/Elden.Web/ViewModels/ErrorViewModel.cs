namespace Elden.Web.ViewModels;

/// <summary>
/// Hata sayfasının içeriği. Durum koduna göre metin değişir; kullanıcı ne olduğunu
/// anlasın ve buradan çıkacak bir yol bulsun diye her hâlde bir eylem sunulur.
/// </summary>
public class ErrorViewModel
{
    /// <summary>HTTP durum kodu. 0 ise kod bilinmiyor demektir (genel hata).</summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// İz kimliği — yalnızca sunucu hatasında gösterilir. Kullanıcı bildirimde bunu
    /// verirse günlükteki isteği bulmak kolaylaşır.
    /// </summary>
    public string? RequestId { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId) && StatusCode >= 500;

    /// <summary>Sayfa başlığı — kısa ve suçlayıcı olmayan.</summary>
    public string Title => StatusCode switch
    {
        404 => "Bu sayfa yok",
        403 => "Buraya giremezsin",
        400 => "İstek anlaşılamadı",
        408 or 429 => "Biraz yavaşla",
        >= 500 => "Bir şeyler ters gitti",
        _ => "Beklenmedik bir şey oldu"
    };

    /// <summary>Ne olduğunu ve ne yapabileceğini söyleyen tek cümle.</summary>
    public string Message => StatusCode switch
    {
        404 => "Aradığın sayfa taşınmış, kaldırılmış ya da adres yanlış yazılmış olabilir.",
        403 => "Bu sayfayı görme yetkin yok. Yanlış hesapla giriş yapmış olabilir misin?",
        400 => "Gönderilen bilgi beklediğimiz biçimde değildi. Formu tekrar doldurup dener misin?",
        408 => "İstek zaman aşımına uğradı. Bağlantını kontrol edip tekrar dene.",
        429 => "Kısa sürede çok fazla istek gönderdin. Birkaç dakika sonra tekrar dene.",
        >= 500 => "Hata bizde, sende değil. Kaydını aldık; birazdan tekrar denersen büyük ihtimalle çalışır.",
        _ => "Ne olduğunu tam çözemedik. Tekrar denemek çoğu zaman işe yarıyor."
    };

    /// <summary>404'te aramaya yönlendirmek anlamlı; sunucu hatasında değil.</summary>
    public bool SuggestSearch => StatusCode is 404 or 403;
}
