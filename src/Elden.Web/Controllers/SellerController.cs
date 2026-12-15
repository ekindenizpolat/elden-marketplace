using Elden.Web.Helpers;
using Elden.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>Satıcı profili (1g). Rota kimlikle: /satici/{id}.</summary>
public class SellerController(SellerService sellers, FavoriteService favorites) : Controller
{
    [HttpGet("/satici/{id:guid}")]
    public async Task<IActionResult> Profile(Guid id, CancellationToken cancellationToken)
    {
        var profile = await sellers.GetProfileAsync(id, cancellationToken);

        if (profile is null)
        {
            return NotFound();
        }

        if (User.UserId() is { } userId)
        {
            ViewData["FavoriteIds"] = await favorites.GetFavoriteIdsAsync(userId, cancellationToken);
        }

        return View("Satici", profile);
    }
}
