using Elden.Web.Helpers;
using Elden.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>İlan detayı (1d). Rota: /ilan/{slug}-{id}.</summary>
public class ListingController(ListingService listings, FavoriteService favorites) : Controller
{
    [HttpGet("/ilan/{slugAndId}")]
    public async Task<IActionResult> Detail(string slugAndId, CancellationToken cancellationToken)
    {
        if (!TryReadId(slugAndId, out var id))
        {
            return NotFound();
        }

        // Sayaç okumadan önce artar ki sayfa kendi görüntülenmesini de göstersin.
        // Yanlış slug'la gelen istek de sayılır; ardından gelen kanonik istek aynı
        // ziyaretçi penceresine düştüğü için ikinci kez sayılmaz.
        await listings.RegisterViewAsync(id, User.UserId(), ViewerKey(), cancellationToken);

        var listing = await listings.GetDetailAsync(id, cancellationToken);

        if (listing is null)
        {
            return NotFound();
        }

        // Başlık değişmiş olabilir: doğru slug'a kalıcı yönlendir (tek kanonik adres).
        var canonical = $"{listing.Slug}-{listing.Id}";

        if (!string.Equals(slugAndId, canonical, StringComparison.Ordinal))
        {
            return RedirectPermanent($"/ilan/{canonical}");
        }

        // Hem "Kaydet" düğmesi hem benzer ilan kartlarındaki kalpler için.
        if (User.UserId() is { } userId)
        {
            ViewData["FavoriteIds"] = await favorites.GetFavoriteIdsAsync(userId, cancellationToken);
        }

        return View("Detay", listing);
    }

    /// <summary>
    /// Görüntülenme sayacının ziyaretçi anahtarı: oturum açmışsa kullanıcı kimliği, değilse
    /// IP. Hız sınırının kullandığı ayrımın aynısı (bkz. <c>Program.cs</c>).
    /// </summary>
    private string ViewerKey() =>
        User.UserId()?.ToString()
        ?? HttpContext.Connection.RemoteIpAddress?.ToString()
        ?? "bilinmeyen";

    /// <summary>Slug'ın kendisinde de tire var; kimlik son 36 karakter.</summary>
    private static bool TryReadId(string slugAndId, out Guid id)
    {
        id = Guid.Empty;

        if (string.IsNullOrWhiteSpace(slugAndId) || slugAndId.Length < 36)
        {
            return false;
        }

        return Guid.TryParse(slugAndId[^36..], out id);
    }
}
