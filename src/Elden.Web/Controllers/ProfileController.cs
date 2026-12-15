using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Controllers;

/// <summary>
/// Kendi profil sayfası (/profil). Tuvalde ayrı bir hesap ekranı yok — 1g'nin başlık dili ve
/// Nocturne bileşenleriyle kurulur. Herkese görünen hâli için /satici/{id} ayrıdır.
/// </summary>
[Authorize]
public class ProfileController(AccountService accounts, DraftService drafts) : Controller
{
    private Guid UserId => User.RequireUserId();

    [HttpGet("/profil")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "bolum")] string? section, CancellationToken cancellationToken)
    {
        var model = await BuildModelAsync(cancellationToken, section);

        return model is null ? NotFound() : View("Profil", model);
    }

    [HttpPost("/profil")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(ProfileEditViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await accounts.UpdateProfileAsync(UserId, form);

            if (result.Succeeded)
            {
                // Kalıcı konum burasıdır. Geçici seçim (nav'daki seçici, arama süzgeci)
                // çerezde duruyor ve okumada çerez öncelikli — tazelenmezse kullanıcı
                // adresini değiştirdiği hâlde eski geçici seçimi görmeye devam ederdi.
                LocationCookie.Write(
                    HttpContext, new UserLocation(form.City, form.District));

                Flash.Ok(TempData, "Profilin güncellendi.");
                return Redirect("/profil");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        var model = await BuildModelAsync(cancellationToken);

        return model is null ? NotFound() : View("Profil", model);
    }

    /// <summary>
    /// Şifre değiştirme. Oturum açıkken sıfırlama akışına (e-postaya kod) gönderilmesi
    /// gereksizdi — kimlik burada mevcut şifreyle kanıtlanır.
    /// </summary>
    [HttpPost("/profil/sifre")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await accounts.ChangePasswordAsync(
                UserId, form.CurrentPassword, form.NewPassword, cancellationToken);

            if (result.Succeeded)
            {
                Flash.Ok(TempData, "Şifren güncellendi. Diğer cihazlardaki oturumların kapatıldı.");

                return Redirect("/profil?bolum=hesap");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        var failed = await BuildModelAsync(cancellationToken, "hesap");

        return failed is null ? NotFound() : View("Profil", failed);
    }

    // /profil/iki-adimli kaldırıldı: iki adımlı giriş artık zorunlu, kapatılacak bir
    // anahtar yok. Profil ekranı durumu yalnızca gösterir.

    /// <summary>Profil fotoğrafı yükleme — sayfa yenilenmeden, ızgaradaki fotoğraf ucu gibi.</summary>
    [HttpPost("/profil/foto")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Dosya gelmedi." });
        }

        await using var stream = file.OpenReadStream();
        var result = await accounts.SaveAvatarAsync(UserId, stream, file.FileName, cancellationToken);

        return result.Succeeded && result.Value is { } url
            ? Json(new { url })
            : BadRequest(new { error = result.Errors.FirstOrDefault() ?? "Fotoğraf yüklenemedi." });
    }

    [HttpPost("/profil/foto/sil")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveAvatar(CancellationToken cancellationToken)
    {
        var result = await accounts.RemoveAvatarAsync(UserId, cancellationToken);

        return result.Succeeded
            ? Json(new { removed = true })
            : BadRequest(new { error = result.Errors.FirstOrDefault() ?? "Fotoğraf silinemedi." });
    }

    private async Task<ProfilViewModel?> BuildModelAsync(
        CancellationToken cancellationToken, string? section = null)
    {
        var profile = await accounts.GetProfileAsync(UserId);

        if (profile is null)
        {
            return null;
        }

        var active = section == ProfileNav.Account ? ProfileNav.Account : ProfileNav.Profile;
        var nav = await accounts.GetNavAsync(UserId, active, cancellationToken);

        if (nav is null)
        {
            return null;
        }

        return new ProfilViewModel
        {
            Profile = profile,
            Nav = nav,
            Provinces = await drafts.GetLocationsAsync(cancellationToken),
            Section = active
        };
    }
}
