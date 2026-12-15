using Elden.Web.Formatting;
using Elden.Web.Helpers;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Bildirimler (/bildirimler). Mesaj, fiyat değişikliği, ilanın başına gelenler ve
/// yönetimin kararları tek listede toplanır.
/// </summary>
[Authorize]
public class NotificationsController(NotificationService notifications, AccountService accounts) : Controller
{
    private Guid UserId => User.RequireUserId();

    [HttpGet("/bildirimler")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "f")] string? filter, CancellationToken cancellationToken)
    {
        ViewData["ProfileNav"] = await accounts.GetNavAsync(
            UserId, ProfileNav.Notifications, cancellationToken);

        return View("Bildirimler", await notifications.GetAsync(
            UserId, onlyUnread: filter == "okunmamis", cancellationToken));
    }

    /// <summary>
    /// Bildirime tıklanınca: okundu işaretlenir, sonra hedefe gidilir. Ara durak şart —
    /// hedefe doğrudan bağlansaydı satır okunmamış kalırdı, JS kapalıyken de çalışmalı.
    /// </summary>
    [HttpGet("/bildirimler/{id:guid}")]
    public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken)
    {
        await notifications.MarkReadAsync(UserId, id, cancellationToken);

        var target = await notifications.GetUrlAsync(UserId, id, cancellationToken);

        // Açık adres yalnızca uygulama içine gider: bildirimin adresi dışarıdan gelmese de
        // yönlendirme açığı bir kez açıldı mı kapanmıyor.
        return target is not null && Url.IsLocalUrl(target)
            ? Redirect(target)
            : Redirect("/bildirimler");
    }

    [HttpPost("/bildirimler/okundu")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var marked = await notifications.MarkAllReadAsync(UserId, cancellationToken);

        Flash.Note(TempData, marked > 0
            ? $"{Turkish.Number(marked)} bildirim okundu olarak işaretlendi."
            : "Okunmamış bildirimin yoktu.");

        return Redirect("/bildirimler");
    }
}
