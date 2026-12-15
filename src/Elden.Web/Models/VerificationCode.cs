namespace Elden.Web.Models;

/// <summary>Kodun ne için üretildiği. Bir amacın kodu başka bir amaçta kullanılamaz.</summary>
public enum VerificationPurpose
{
    /// <summary>Şifre sıfırlama (2c).</summary>
    SifreSifirlama = 0,

    /// <summary>Kayıt sonrası e-posta doğrulama.</summary>
    EpostaDogrulama = 1,

    /// <summary>İki adımlı girişin ikinci adımı.</summary>
    IkiAdimliGiris = 2
}

/// <summary>
/// 6 haneli doğrulama kodu. Kodun kendisi saklanmaz — yalnızca tuzlanmış özeti.
/// 10 dakika geçerli, en fazla <see cref="MaxAttempts"/> deneme.
///
/// Üç akış da (şifre sıfırlama, e-posta doğrulama, iki adımlı giriş) aynı mekaniği
/// istiyordu: tek kullanımlık kod, deneme sınırı, yeniden gönderme bekleme süresi.
/// Üç ayrı tablo yerine <see cref="Purpose"/> ile ayrılan tek tablo tutuluyor.
/// </summary>
public class VerificationCode : Entity
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Yeniden gönder düğmesi bu süre dolmadan etkinleşmez (tasarımda 60 sn geri sayım).</summary>
    public static readonly TimeSpan ResendDelay = TimeSpan.FromSeconds(60);

    public Guid UserId { get; set; }

    public VerificationPurpose Purpose { get; set; }

    public required byte[] CodeHash { get; set; }
    public required byte[] Salt { get; set; }

    /// <summary>Kodun gönderildiği yer — e-posta adresi veya telefon; ekranda maskeli gösterilir.</summary>
    public required string Destination { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    public int AttemptCount { get; set; }

    /// <summary>Kod doğrulandığında dolar; şifre sıfırlamanın 3. adımı bu bileti bekler.</summary>
    public DateTime? VerifiedAt { get; set; }

    /// <summary>Bilet kullanıldığında dolar — tek kullanımlıktır.</summary>
    public DateTime? ConsumedAt { get; set; }

    /// <summary>
    /// Kod hâlâ denenebilir mi? Üç koşul birlikte: kullanılmamış, süresi dolmamış ve
    /// deneme hakkı bitmemiş. Yanlış kod da denemeyi harcar — 6 hanenin entropisi düşük,
    /// asıl koruma deneme sınırı.
    /// </summary>
    public bool IsUsable(DateTime utcNow) =>
        ConsumedAt is null && ExpiresAt > utcNow && AttemptCount < MaxAttempts;
}
