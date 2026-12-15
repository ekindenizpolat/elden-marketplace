using System.Diagnostics;
using Elden.Web.Helpers;
using Microsoft.AspNetCore.Diagnostics;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>Ana sayfa (1a). "Yakınında" şeridi kullanıcının seçtiği il/ilçeyi gösterir.</summary>
public class HomeController(
    ListingService listings,
    FavoriteService favorites,
    LocationService locations,
    BanGuard bans) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var location = await locations.ResolveAsync(
            User.UserId(), LocationCookie.Read(HttpContext), cancellationToken);

        var centre = await locations.GetCentreAsync(location, cancellationToken);

        var model = await listings.GetHomePageAsync(location, centre, cancellationToken);

        if (User.UserId() is { } userId)
        {
            ViewData["FavoriteIds"] = await favorites.GetFavoriteIdsAsync(userId, cancellationToken);
        }

        return View(model);
    }

    /// <summary>
    /// Askıya alınmış hesabın gördüğü ekran. Askı kalktığında (ya da süresi dolduğunda)
    /// kullanıcı burada tutulmaz — ana sayfaya gönderilir.
    /// </summary>
    [Route("/engellendi")]
    public async Task<IActionResult> Banned(CancellationToken cancellationToken)
    {
        if (User.UserId() is not { } userId)
        {
            return Redirect("/giris");
        }

        var ban = await bans.GetAsync(userId, cancellationToken);

        return ban is null
            ? Redirect("/")
            : View("Engellendi", new BannedViewModel(ban.Reason, ban.BannedAt, ban.ExpiresAt));
    }

    /// <summary>
    /// Hata sayfası. İki yerden gelinir: gövdesiz durum kodları (404, 403 …) için
    /// <c>UseStatusCodePagesWithReExecute</c>, yakalanmamış istisnalar için
    /// <c>UseExceptionHandler</c>. Kod adreste taşınır, metni model seçer.
    ///
    /// Yanıtın durum kodu korunur: sayfa 200 dönerse arama motorları silinmiş ilanı
    /// yaşıyor sanır, tarayıcı da hatayı hata olarak görmez.
    /// </summary>
    [Route("/hata/{code:int?}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code)
    {
        // Yeniden çalıştırmada özgün istisna buradan okunur; kod verilmediyse 500 sayılır.
        var status = code ?? (HttpContext.Features.Get<IExceptionHandlerFeature>() is not null
            ? StatusCodes.Status500InternalServerError
            : HttpContext.Response.StatusCode);

        if (status is < 400 or > 599)
        {
            status = StatusCodes.Status500InternalServerError;
        }

        Response.StatusCode = status;

        return View(new ErrorViewModel
        {
            StatusCode = status,
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
