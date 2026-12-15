using System.ComponentModel.DataAnnotations;
using Elden.Web.Helpers;

namespace Elden.Web.ViewModels;

/// <summary>2a — giriş.</summary>
public class LoginViewModel
{
    [Required(ErrorMessage = "E-posta veya telefonunu yazar mısın?")]
    public string EmailOrPhone { get; set; } = "";

    [Required(ErrorMessage = "Şifreni yazar mısın?")]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <summary>2b — kayıt.</summary>
public class RegisterViewModel
{
    [Required(ErrorMessage = "Adını yazar mısın?")]
    [StringLength(64)]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Soyadını yazar mısın?")]
    [StringLength(64)]
    public string LastName { get; set; } = "";

    [Required(ErrorMessage = "E-posta adresini yazar mısın?")]
    [EmailAddress(ErrorMessage = "Bu e-posta adresi geçerli görünmüyor.")]
    [StringLength(256)]
    public string Email { get; set; } = "";

    [TurkishMobile]
    public string? Phone { get; set; }

    // 2b ekranındaki üç ölçüt: 8+ karakter, bir rakam, bir büyük harf.
    [Required(ErrorMessage = "Bir şifre belirle.")]
    [StrongPassword]
    public string Password { get; set; } = "";

    public bool MarketingOptIn { get; set; }
}

/// <summary>2c, 1. adım — kodu iste.</summary>
public class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "E-posta veya telefonunu yazar mısın?")]
    public string EmailOrPhone { get; set; } = "";
}

/// <summary>
/// 6 haneli kod ekranının formu. Adı 2c'den (şifre sıfırlama) geliyor ama üç ekran da
/// bunu kullanır: şifre sıfırlama, e-posta doğrulama ve iki adımlı giriş. Alanlar
/// üçünde de aynı — kod, maskeli hedef ve geri sayım; ayrı model açmak kopya olurdu.
/// </summary>
public class ResetCodeViewModel
{
    [Required(ErrorMessage = "Kodu yazar mısın?")]
    [RegularExpression("^[0-9]{6}$", ErrorMessage = "Kod 6 haneli olmalı.")]
    public string Code { get; set; } = "";

    /// <summary>Ekranda gösterilen hedef: e-posta olduğu gibi, telefon maskeli.</summary>
    public string MaskedDestination { get; set; } = "";

    /// <summary>Yeniden gönder formunun geri postaladığı, kullanıcının yazdığı hâli.</summary>
    public string Destination { get; set; } = "";

    /// <summary>Yeniden gönder düğmesinin etkinleşeceği ana kadar kalan saniye.</summary>
    public int ResendInSeconds { get; set; }
}

/// <summary>2c, 3. adım — yeni şifre.</summary>
public class NewPasswordViewModel
{
    [Required(ErrorMessage = "Yeni şifreni belirle.")]
    [StrongPassword]
    public string Password { get; set; } = "";

    [Compare(nameof(Password), ErrorMessage = "İki şifre birbirini tutmuyor.")]
    public string PasswordConfirm { get; set; } = "";
}

/// <summary>
/// Profildeki şifre değiştirme. Sıfırlama akışından ayrı: orada kimlik e-postaya giden
/// kodla kanıtlanır, burada oturum zaten açık olduğu için mevcut şifre sorulur.
/// </summary>
public class ChangePasswordViewModel
{
    [Required(ErrorMessage = "Mevcut şifreni yaz.")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Yeni şifreni belirle.")]
    [StrongPassword]
    public string NewPassword { get; set; } = "";

    [Compare(nameof(NewPassword), ErrorMessage = "İki şifre birbirini tutmuyor.")]
    public string NewPasswordConfirm { get; set; } = "";
}

/// <summary>/profil formundaki düzenlenebilir alanlar — iletişim bilgileri buradan değişmez.</summary>
public class ProfileEditViewModel
{
    [Required(ErrorMessage = "Adını yaz — ilanlarında ve mesajlarında bu görünür.")]
    [StringLength(60, ErrorMessage = "Ad en fazla 60 karakter olabilir.")]
    public string DisplayName { get; set; } = "";

    [StringLength(500, ErrorMessage = "Tanıtım en fazla 500 karakter olabilir.")]
    public string? Bio { get; set; }

    [StringLength(40)]
    public string? City { get; set; }

    [StringLength(40)]
    public string? District { get; set; }
}

/// <summary>
/// Şifre kuralı tek yerde: 8+ karakter, bir rakam, bir büyük harf. Hangi ölçüt eksikse
/// onun kendi metnini döndürür — 2b ekranındaki üç maddeli gösterge bunu bekler.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class StrongPasswordAttribute : ValidationAttribute
{
    private const string UppercaseLetters = "ABCÇDEFGĞHIİJKLMNOÖPQRSŞTUÜVWXYZ";

    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        // Boşluğu [Required] bildirir; burada ikinci bir hata üretilmez.
        if (value is not string password || password.Length == 0)
        {
            return ValidationResult.Success;
        }

        string? error = password switch
        {
            { Length: < 8 } => "Şifre en az 8 karakter olmalı.",
            _ when !password.Any(char.IsDigit) => "Şifrede en az bir rakam olmalı.",
            _ when !password.Any(c => UppercaseLetters.Contains(c, StringComparison.Ordinal)) =>
                "Şifrede en az bir büyük harf olmalı.",
            _ => null
        };

        return error is null ? ValidationResult.Success : new ValidationResult(error, [context.MemberName!]);
    }
}

/// <summary>TR cep numarası — boş bırakılabilir, doluysa <see cref="TurkishPhone"/> kuralına uyar.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class TurkishMobileAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            return ValidationResult.Success;
        }

        return TurkishPhone.IsValid(text)
            ? ValidationResult.Success
            : new ValidationResult("Telefon 5 ile başlayan 10 haneli olmalı.", [context.MemberName!]);
    }
}
