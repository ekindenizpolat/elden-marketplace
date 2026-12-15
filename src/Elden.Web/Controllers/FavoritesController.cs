using Elden.Web.Helpers;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Favoriler (1i). Kalp düğmesi iyimser çalışır: arayüz önce boyar, bu uçlar arkadan kaydeder;
/// hata dönerse arayüz geri alır.
/// </summary>
[Authorize]
public class FavoritesController(FavoriteService favorites, AccountService accounts) : Controller
{
    [HttpGet("/favorilerim")]
    public async Task<IActionResult> Index([FromQuery(Name = "f")] string? filter, CancellationToken cancellationToken)
    {
        var model = await favorites.GetFavoritesAsync(User.RequireUserId(), filter, cancellationToken);

        // Hesap ekranlarının ortak sol sütunu — sayfa değişince gezinme yerinde kalır.
        ViewData["ProfileNav"] = await accounts.GetNavAsync(
            User.RequireUserId(), ProfileNav.Favorites, cancellationToken);

        return View("Favorilerim", model);
    }

    [HttpPost("/favori/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(Guid id, CancellationToken cancellationToken)
    {
        var result = await favorites.AddAsync(User.RequireUserId(), id, cancellationToken);

        return result.Succeeded
            ? Json(new { saved = true })
            : BadRequest(new { error = result.Errors.FirstOrDefault() });
    }

    [HttpPost("/favori/{id:guid}/kaldir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        await favorites.RemoveAsync(User.RequireUserId(), id, cancellationToken);

        return Json(new { removed = true });
    }
}
