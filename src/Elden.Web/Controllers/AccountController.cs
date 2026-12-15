using Elden.Web.Helpers;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Elden.Web.Controllers;

/// <summary>Hesap ekranları: giriş (2a), kayıt (2b), şifre sıfırlama (2c).</summary>
public class AccountController(AccountService accounts, IAuthenticationSchemeProvider schemes) : Controller
{
    // Kod ekranlarının adımlar arası durumu; TempData çerezinde taşınır. Üç akış da
    // (şifre sıfırlama, e-posta doğrulama, iki adımlı giriş) aynı anahtarları kullanır —
    // aynı anda yalnızca biri açık olur.
    private const string CodeIdKey = "kod.id";
    private const string CodeDestinationKey = "kod.hedef";
    private const string CodeTypedKey = "kod.yazilan";
    private const string CodeResendAtKey = "kod.yeniden";

    /// <summary>Yalnızca şifre sıfırlamada: kod doğrulandı, 3. adım açılabilir.</summary>
    private const string ResetVerifiedKey = "sifirlama.dogrulandi";

    /// <summary>İki adımlı girişte, kodu doğrulayınca oturumu açılacak kullanıcı.</summary>
    private const string TwoFactorUserKey = "giris.kullanici";
    private const string TwoFactorRememberKey = "giris.hatirla";
    private const string ReturnUrlKey = "giris.donus";

    [HttpGet("/giris")]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl) =>
        View("Giris", new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost("/giris")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Giris", form);
        }

        // "Beni hatırla" ikinci adımın sonunda uygulanır — oturumu orası açıyor.
        var result = await accounts.SignInAsync(form.EmailOrPhone, form.Password);

        if (!result.Succeeded || result.Value is not { } step)
        {
            AddErrors(result);
            return View("Giris", form);
        }

        switch (step.State)
        {
            // Doğrulanmamış hesapla giriş denendi: şifre doğru, eksik olan e-posta onayı.
            case SignInState.EpostaDogrulanmali:
            {
                var ticket = await accounts.RequestEmailConfirmationAsync(step.Email!, cancellationToken);
                StoreCodeState(ticket, step.Email!);

                return RedirectToAction(nameof(ConfirmEmail));
            }

            case SignInState.IkinciAdimGerekli:
            {
                var ticket = await accounts.RequestTwoFactorCodeAsync(step.UserId!.Value, cancellationToken);

                if (ticket is null)
                {
                    ModelState.AddModelError(string.Empty, "Giriş doğrulaması başlatılamadı.");
                    return View("Giris", form);
                }

                StoreCodeState(ticket, step.Email ?? "");
                TempData[TwoFactorUserKey] = step.UserId!.Value;
                TempData[TwoFactorRememberKey] = form.RememberMe;
                TempData[ReturnUrlKey] = form.ReturnUrl;

                return RedirectToAction(nameof(TwoFactor));
            }

            default:
                return RedirectToLocal(form.ReturnUrl);
        }
    }

    [HttpPost("/cikis")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await accounts.SignOutAsync();
        return Redirect("/");
    }

    [HttpGet("/kayit")]
    [AllowAnonymous]
    public IActionResult Register() => View("Kayit", new RegisterViewModel());

    [HttpPost("/kayit")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("Kayit", form);
        }

        var result = await accounts.RegisterAsync(form, cancellationToken);

        if (!result.Succeeded || result.Value is not { } ticket)
        {
            AddErrors(result);
            return View("Kayit", form);
        }

        // Hesap açıldı ama doğrulanmadı: oturum, kod girildikten sonra açılır.
        StoreCodeState(ticket, form.Email.Trim());

        return RedirectToAction(nameof(ConfirmEmail));
    }

    // — e-posta doğrulama —

    /// <summary>
    /// Kod ekranı. Bilet TempData'da taşınır; doğrudan adres yazılarak gelinirse
    /// (bilet yoksa) girişe döner — kod ekranı tek başına anlamlı değil.
    /// </summary>
    [HttpGet("/eposta-dogrula")]
    [AllowAnonymous]
    public IActionResult ConfirmEmail()
    {
        if (ReadCodeId() is null)
        {
            return RedirectToAction(nameof(Login));
        }

        KeepCodeState();

        return View("EpostaDogrula", new ResetCodeViewModel
        {
            MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "",
            Destination = TempData.Peek(CodeTypedKey) as string ?? "",
            ResendInSeconds = RemainingResendSeconds()
        });
    }

    /// <summary>
    /// Kodu doğrular. Başarılıysa hesap açılır ve oturum da açılır (servis tarafında);
    /// kullanıcı ayrıca giriş formuna uğramaz.
    /// </summary>
    [HttpPost("/eposta-dogrula")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmEmail(ResetCodeViewModel form, CancellationToken cancellationToken)
    {
        var codeId = ReadCodeId();

        if (codeId is null)
        {
            return RedirectToAction(nameof(Login));
        }

        if (ModelState.IsValid)
        {
            var result = await accounts.ConfirmEmailAsync(codeId.Value, form.Code, cancellationToken);

            if (result.Succeeded)
            {
                ClearCodeState();
                TempData["hesap.bilgi"] = "E-postan doğrulandı. Hoş geldin!";

                return Redirect("/");
            }

            AddErrors(result);
        }

        KeepCodeState();

        form.MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "";
        form.Destination = TempData.Peek(CodeTypedKey) as string ?? "";
        form.ResendInSeconds = RemainingResendSeconds();

        return View("EpostaDogrula", form);
    }

    /// <summary>Kodu yeniden gönder — kod ekranındaki geri sayım bitince etkinleşir.</summary>
    [HttpPost("/eposta-dogrula/yeniden")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendEmailConfirmation(
        string destination, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(destination))
        {
            var ticket = await accounts.RequestEmailConfirmationAsync(destination, cancellationToken);
            StoreCodeState(ticket, destination.Trim());
        }

        return RedirectToAction(nameof(ConfirmEmail));
    }

    // — iki adımlı giriş —

    /// <summary>
    /// Girişin ikinci adımı. Şifre bir önceki adımda doğrulandı ama oturum <b>açılmadı</b>;
    /// bekleyen kullanıcı TempData'da tutulur. Bilet ya da kullanıcı yoksa girişe döner.
    /// </summary>
    [HttpGet("/giris/dogrula")]
    [AllowAnonymous]
    public IActionResult TwoFactor()
    {
        if (ReadCodeId() is null || ReadTwoFactorUserId() is null)
        {
            return RedirectToAction(nameof(Login));
        }

        KeepCodeState();

        return View("GirisDogrula", new ResetCodeViewModel
        {
            MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "",
            Destination = TempData.Peek(CodeTypedKey) as string ?? "",
            ResendInSeconds = RemainingResendSeconds()
        });
    }

    /// <summary>
    /// Kodu doğrular ve oturumu açar. "Beni hatırla" ile dönüş adresi ilk adımdan
    /// taşınır — kullanıcı giriş öncesi baktığı sayfaya döner.
    /// </summary>
    [HttpPost("/giris/dogrula")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TwoFactor(ResetCodeViewModel form, CancellationToken cancellationToken)
    {
        var codeId = ReadCodeId();

        if (codeId is null || ReadTwoFactorUserId() is null)
        {
            return RedirectToAction(nameof(Login));
        }

        if (ModelState.IsValid)
        {
            var rememberMe = TempData.Peek(TwoFactorRememberKey) is true;
            var returnUrl = TempData.Peek(ReturnUrlKey) as string;

            var result = await accounts.VerifyTwoFactorAsync(
                codeId.Value, form.Code, rememberMe, cancellationToken);

            if (result.Succeeded)
            {
                ClearCodeState();

                return RedirectToLocal(returnUrl);
            }

            AddErrors(result);
        }

        KeepCodeState();

        form.MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "";
        form.Destination = TempData.Peek(CodeTypedKey) as string ?? "";
        form.ResendInSeconds = RemainingResendSeconds();

        return View("GirisDogrula", form);
    }

    /// <summary>
    /// Giriş kodunu yeniden gönderir. Hedef adres formdan gelmez, bekleyen kullanıcıdan
    /// okunur — aksi hâlde kod başka bir adrese yönlendirilebilirdi.
    /// </summary>
    [HttpPost("/giris/dogrula/yeniden")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendTwoFactor(CancellationToken cancellationToken)
    {
        if (ReadTwoFactorUserId() is { } userId
            && await accounts.RequestTwoFactorCodeAsync(userId, cancellationToken) is { } ticket)
        {
            StoreCodeState(ticket, TempData.Peek(CodeTypedKey) as string ?? "");
            TempData[TwoFactorUserKey] = userId;
        }

        KeepCodeState();

        return RedirectToAction(nameof(TwoFactor));
    }

    /// <summary>Kayıt formundaki canlı e-posta kontrolü (400 ms debounce ile çağrılır).</summary>
    [HttpGet("/hesap/eposta-musait")]
    [AllowAnonymous]
    public async Task<IActionResult> IsEmailAvailable(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Json(new { available = false });
        }

        return Json(new { available = await accounts.IsEmailAvailableAsync(email) });
    }

    [HttpGet("/sifre-sifirla")]
    [AllowAnonymous]
    public IActionResult ForgotPassword() => View("SifreSifirla", new ForgotPasswordViewModel());

    [HttpPost("/sifre-sifirla")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View("SifreSifirla", form);
        }

        var ticket = await accounts.RequestPasswordResetAsync(form.EmailOrPhone, cancellationToken);

        StoreCodeState(ticket, form.EmailOrPhone.Trim());

        return RedirectToAction(nameof(ResetCode));
    }

    [HttpGet("/sifre-sifirla/kod")]
    [AllowAnonymous]
    public IActionResult ResetCode()
    {
        if (ReadCodeId() is null)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        KeepCodeState();

        return View("SifreSifirlaKod", new ResetCodeViewModel
        {
            MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "",
            Destination = TempData.Peek(CodeTypedKey) as string ?? "",
            ResendInSeconds = RemainingResendSeconds()
        });
    }

    [HttpPost("/sifre-sifirla/kod")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetCode(ResetCodeViewModel form, CancellationToken cancellationToken)
    {
        var resetId = ReadCodeId();

        if (resetId is null)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (ModelState.IsValid)
        {
            var result = await accounts.VerifyResetCodeAsync(resetId.Value, form.Code, cancellationToken);

            if (result.Succeeded)
            {
                KeepCodeState();
                TempData[ResetVerifiedKey] = true;

                return RedirectToAction(nameof(NewPassword));
            }

            AddErrors(result);
        }

        KeepCodeState();

        form.MaskedDestination = TempData.Peek(CodeDestinationKey) as string ?? "";
        form.Destination = TempData.Peek(CodeTypedKey) as string ?? "";
        form.ResendInSeconds = RemainingResendSeconds();

        return View("SifreSifirlaKod", form);
    }

    [HttpGet("/sifre-sifirla/yeni")]
    [AllowAnonymous]
    public IActionResult NewPassword()
    {
        if (ReadCodeId() is null || TempData.Peek(ResetVerifiedKey) is not true)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        KeepCodeState();

        return View("SifreSifirlaYeni", new NewPasswordViewModel());
    }

    [HttpPost("/sifre-sifirla/yeni")]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NewPassword(NewPasswordViewModel form, CancellationToken cancellationToken)
    {
        var resetId = ReadCodeId();

        if (resetId is null || TempData.Peek(ResetVerifiedKey) is not true)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (ModelState.IsValid)
        {
            var result = await accounts.ResetPasswordAsync(resetId.Value, form.Password, cancellationToken);

            if (result.Succeeded)
            {
                // Bilet tüketildi — akış durumu kalmasın, geri tuşuyla forma dönülmesin.
                ClearCodeState();
                TempData["hesap.bilgi"] = "Şifren güncellendi. Yeni şifrenle giriş yapabilirsin.";

                return RedirectToAction(nameof(Login));
            }

            AddErrors(result);
        }

        KeepCodeState();

        return View("SifreSifirlaYeni", form);
    }

    /// <summary>Google/Apple düğmeleri (2a, 2b). Sağlayıcı yapılandırılmamışsa açıkça söyler.</summary>
    [HttpPost("/giris/harici")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExternalLogin(string provider, string? returnUrl)
    {
        var available = await schemes.GetAllSchemesAsync();

        if (available.All(s => s.Name != provider))
        {
            TempData["hesap.bilgi"] = $"{provider} ile giriş henüz açık değil.";
            return RedirectToAction(nameof(Login), new { returnUrl });
        }

        var redirectUrl = Url.Action(nameof(Login), new { returnUrl });
        var properties = new AuthenticationProperties { RedirectUri = redirectUrl };

        return Challenge(properties, provider);
    }

    private void AddErrors(Result result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }

    /// <summary>
    /// TempData çerezi JSON'a serileşirken Guid ve DateTime görünümlü metinleri geri
    /// okurken kendi tiplerine çeviriyor — bu yüzden hem tipli hem metin hâli ele alınır.
    /// </summary>
    private Guid? ReadCodeId() => TempData.Peek(CodeIdKey) switch
    {
        Guid id => id,
        string text when Guid.TryParse(text, out var parsed) => parsed,
        _ => null
    };

    private void ClearCodeState()
    {
        TempData.Remove(CodeIdKey);
        TempData.Remove(CodeDestinationKey);
        TempData.Remove(CodeTypedKey);
        TempData.Remove(CodeResendAtKey);
        TempData.Remove(ResetVerifiedKey);
        TempData.Remove(TwoFactorUserKey);
        TempData.Remove(TwoFactorRememberKey);
        TempData.Remove(ReturnUrlKey);
    }

    /// <summary>Yeni bileti kod ekranlarının okuduğu anahtarlara yazar.</summary>
    private void StoreCodeState(VerificationTicket ticket, string typedDestination)
    {
        TempData[CodeIdKey] = ticket.CodeId;
        TempData[CodeDestinationKey] = ticket.MaskedDestination;
        TempData[CodeTypedKey] = typedDestination;
        TempData[CodeResendAtKey] = ticket.ResendAvailableAt;
    }

    private Guid? ReadTwoFactorUserId() => TempData.Peek(TwoFactorUserKey) switch
    {
        Guid id => id,
        string text when Guid.TryParse(text, out var parsed) => parsed,
        _ => null
    };

    private void KeepCodeState()
    {
        TempData.Keep(CodeIdKey);
        TempData.Keep(CodeDestinationKey);
        TempData.Keep(CodeTypedKey);
        TempData.Keep(CodeResendAtKey);
        TempData.Keep(ResetVerifiedKey);
        TempData.Keep(TwoFactorUserKey);
        TempData.Keep(TwoFactorRememberKey);
        TempData.Keep(ReturnUrlKey);
    }

    private int RemainingResendSeconds()
    {
        var resendAt = TempData.Peek(CodeResendAtKey) switch
        {
            DateTime value => value,
            string text when DateTime.TryParse(text, null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) => parsed,
            _ => (DateTime?)null
        };

        if (resendAt is null)
        {
            return 0;
        }

        var remaining = (int)Math.Ceiling((resendAt.Value - DateTime.UtcNow).TotalSeconds);
        return Math.Clamp(remaining, 0, 60);
    }

    private IActionResult RedirectToLocal(string? returnUrl) =>
        Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : Redirect("/");
}
