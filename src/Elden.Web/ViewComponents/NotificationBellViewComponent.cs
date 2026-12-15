using Elden.Web.Helpers;
using Elden.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.ViewComponents;

/// <summary>
/// Üst çubuktaki zil ve okunmamış rozeti. Bileşen olarak durur çünkü her sayfada var ve
/// hiçbir denetleyici bunun için model taşımamalı — nav'ı basan her ekran bir alan daha
/// doldurmak zorunda kalırdı.
/// </summary>
public class NotificationBellViewComponent(NotificationService notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = HttpContext.User.UserId();

        // Oturum yoksa zil de yok: giriş ekranına götüren boş bir zil kimseye bir şey söylemez.
        var unread = userId is { } id
            ? await notifications.UnreadCountAsync(id, HttpContext.RequestAborted)
            : 0;

        return View(unread);
    }
}
