namespace Elden.Web.Helpers;

/// <summary>
/// Hız sınırı ilke adları. Politikalar <c>Program.cs</c>'te tanımlanır; denetleyiciler
/// <c>[EnableRateLimiting(...)]</c> ile bu sabitleri kullanır.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>Dil modeline giden öneri uçları — kullanıcı başına 5 dakikada 10 istek.</summary>
    public const string Suggestions = "oneri";

    /// <summary>Giriş ve şifre sıfırlama — IP başına 5 dakikada 20 istek.</summary>
    public const string Authentication = "kimlik";

    /// <summary>
    /// Ödeme ucu — kullanıcı başına dakikada 5 deneme. Çift tıklama ve geri tuşuyla
    /// tekrar gönderme çift tahsilat üretebiliyor; sınır bunun üst sınırını çiziyor.
    /// Asıl koruma siparişteki tekillik anahtarı (bkz. <c>Order.IdempotencyKey</c>).
    /// </summary>
    public const string Payment = "odeme";
}
