namespace Elden.Web.ViewModels;

/// <summary>/profil ekranındaki hesap bilgisi — yalnız sahibine gösterilir.</summary>
/// <param name="AvatarUrl">Profil fotoğrafı; yoksa null — o zaman baş harfler gösterilir.</param>
public record OwnProfile(
    Guid Id,
    string DisplayName,
    string Initials,
    string? Email,
    string? Phone,
    bool PhoneVerified,
    string? Bio,
    string? City,
    string? District,
    DateTime CreatedAt,
    string? AvatarUrl,
    bool EmailVerified = false);

/// <summary>Herkese görünen kullanıcı bilgisi — e-posta/telefon taşımaz.</summary>
public record UserSummary(
    Guid Id,
    string DisplayName,
    string Initials,
    DateTime CreatedAt,
    DateTime? LastSeenAt,
    string? City,
    string? District,
    string? Bio,
    string? AvatarUrl);

/// <summary>
/// Hesap ekranlarının ortak sol sütunu (<c>_ProfileNav</c>). Profil, ilanlarım, favorilerim ve
/// mesajlarım aynı gezinmeyi taşır — sayfa değişince sütun yerinde kalır.
/// </summary>
/// <param name="Active">Vurgulanacak satır — <see cref="ProfileNav"/> sabitlerinden biri.</param>
public record ProfileNavViewModel(
    Guid UserId,
    string DisplayName,
    string Initials,
    string? AvatarUrl,
    DateTime CreatedAt,
    int ActiveListingCount,
    int FavoriteCount,
    /// <summary>Fiyatı değişmiş, henüz görülmemiş favori sayısı — satırdaki rozet.</summary>
    int FavoritePriceChangeCount,
    string Active,
    /// <summary>Okunmamış bildirim sayısı — zil satırındaki rozet.</summary>
    int UnreadNotificationCount = 0);

/// <summary>Sol sütundaki satır kimlikleri. Profil bölümleri adreste <c>?bolum=</c> olarak taşınır.</summary>
public static class ProfileNav
{
    public const string Profile = "bilgiler";
    public const string Account = "hesap";
    public const string Listings = "ilanlarim";
    public const string Favorites = "favorilerim";
    public const string Messages = "mesajlar";
    public const string Notifications = "bildirimler";
    public const string Support = "destek";
    public const string Orders = "siparislerim";
    public const string ListingSlots = "ilan-hakki";
}

/// <summary>
/// Baş harf halkası ya da profil fotoğrafı. Her iki hâli de <c>_Avatar</c> partial'ı basar;
/// ölçüyü çağıran ekranın kendi sınıfı verir (<c>seller-head-avatar</c>, <c>chat-head-avatar</c> …).
/// </summary>
public record AvatarDto(string Initials, string? Url, string Class);

/// <param name="CodeId">Kod ekranına taşınan kimlik. Hesap yoksa da üretilir — hesap varlığı sızmaz.</param>
public record VerificationTicket(Guid CodeId, string MaskedDestination, DateTime ResendAvailableAt);

/// <summary>Şifre doğrulandıktan sonra girişin nerede kaldığı.</summary>
public enum SignInState
{
    /// <summary>Oturum açıldı.</summary>
    Tamam = 0,

    /// <summary>E-posta doğrulanmamış; kullanıcı doğrulama ekranına iner.</summary>
    EpostaDogrulanmali = 1,

    /// <summary>İki adımlı giriş açık; koda ihtiyaç var.</summary>
    IkinciAdimGerekli = 2
}

/// <param name="Email">Doğrulama gerekiyorsa kodun gideceği adres.</param>
/// <param name="UserId">İkinci adım gerekiyorsa kodun üretileceği kullanıcı.</param>
public record SignInStep(SignInState State, string? Email = null, Guid? UserId = null)
{
    public static readonly SignInStep Tamam = new(SignInState.Tamam);

    public static SignInStep EpostaDogrulanmali(string email) =>
        new(SignInState.EpostaDogrulanmali, Email: email);

    public static SignInStep IkinciAdimGerekli(Guid userId) =>
        new(SignInState.IkinciAdimGerekli, UserId: userId);
}

/// <summary>/profil sayfasının tamamı: hesap bilgisi + form için il/ilçe listesi.</summary>
public class ProfilViewModel
{
    public required OwnProfile Profile { get; init; }
    public required ProfileNavViewModel Nav { get; init; }
    public IReadOnlyList<ProvinceDto> Provinces { get; init; } = [];

    /// <summary>Tanınmayan değer profil bölümüne düşer — bozuk adres boş sayfa göstermesin.</summary>
    public string Section { get; init; } = ProfileNav.Profile;
}
