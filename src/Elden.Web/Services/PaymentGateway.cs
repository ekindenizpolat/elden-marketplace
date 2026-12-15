using Elden.Web.Helpers;

namespace Elden.Web.Services;

/// <summary>
/// Ödeme isteği. Kart bilgisi <b>yalnızca</b> bu nesnede, yalnızca istek süresince yaşar:
/// hiçbir alanı veritabanına yazılmaz, günlüğe düşmez. Siparişte sadece sağlayıcının
/// referansı ve maskeli son dört hane saklanır.
/// </summary>
/// <param name="CardNumber">Kart numarası — saklanmaz.</param>
public record PaymentRequest(
    string CardNumber,
    string HolderName,
    string ExpiryMonth,
    string ExpiryYear,
    string SecurityCode,
    decimal Amount);

/// <param name="Reference">Sağlayıcı referansı; iade/eşleştirme bunun üzerinden yapılır.</param>
/// <param name="MaskedCard">"**** **** **** 4242" — kullanıcıya gösterilebilir tek kart izi.</param>
public record PaymentResult(bool Approved, string? Reference, string? MaskedCard, string? FailureReason)
{
    public static PaymentResult Success(string reference, string maskedCard) =>
        new(true, reference, maskedCard, null);

    public static PaymentResult Failure(string reason) => new(false, null, null, reason);
}

/// <summary>
/// Ödeme sağlayıcısı cephesi. Gerçek sağlayıcı (iyzico, PayTR, Craftgate …) seçilince
/// yalnızca bu arayüzün yeni bir uygulaması yazılır; sipariş akışı değişmez.
/// </summary>
public interface IPaymentGateway
{
    Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sağlayıcı bağlanana kadar kullanılan sahte cephe. Gerçek para hareketi yoktur.
///
/// Kart numarasının Luhn sağlaması yine de yapılır; ayrıca <b>son hanesi 0 olan kartlar
/// reddedilir</b> ki red yolu da denenebilsin. Sınama kartları:
/// <list type="bullet">
///   <item><c>4242 4242 4242 4242</c> — onaylanır.</item>
///   <item><c>4000 0000 0000 0010</c> — reddedilir (banka reddi).</item>
/// </list>
/// Dikkat: onaylanan kartın son hanesini 0 yapmak <i>red</i> değil "geçersiz kart" verir —
/// Luhn bozulur. Red denemek için yukarıdaki kartı kullan. Sağlayıcı gelince sınıf silinir.
/// </summary>
public class FakePaymentGateway(ILogger<FakePaymentGateway> logger) : IPaymentGateway
{
    public Task<PaymentResult> ChargeAsync(
        PaymentRequest request, CancellationToken cancellationToken = default)
    {
        var digits = new string(request.CardNumber.Where(char.IsDigit).ToArray());

        if (digits.Length is < 13 or > 19 || !IsLuhnValid(digits))
        {
            return Task.FromResult(PaymentResult.Failure("Kart numarası geçersiz."));
        }

        if (request.Amount <= 0)
        {
            return Task.FromResult(PaymentResult.Failure("Tutar geçersiz."));
        }

        // Sınama kolaylığı: 0 ile biten kart reddedilir.
        if (digits[^1] == '0')
        {
            logger.LogInformation("[SAHTE ÖDEME] Reddedildi — tutar {Amount}", request.Amount);

            return Task.FromResult(PaymentResult.Failure(
                "Banka ödemeyi reddetti. Başka bir kartla dener misin?"));
        }

        var reference = $"SAHTE-{SequentialGuid.Create():N}"[..24];
        var masked = $"**** **** **** {digits[^4..]}";

        // Tutar ve referans günlüğe düşer; kart numarası asla.
        logger.LogInformation(
            "[SAHTE ÖDEME] Onaylandı — tutar {Amount}, referans {Reference}", request.Amount, reference);

        return Task.FromResult(PaymentResult.Success(reference, masked));
    }

    /// <summary>Kart numarasının kendi sağlaması. Yazım hatasını sağlayıcıya gitmeden yakalar.</summary>
    private static bool IsLuhnValid(string digits)
    {
        var sum = 0;
        var alternate = false;

        for (var index = digits.Length - 1; index >= 0; index--)
        {
            var value = digits[index] - '0';

            if (alternate)
            {
                value *= 2;

                if (value > 9)
                {
                    value -= 9;
                }
            }

            sum += value;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }
}
