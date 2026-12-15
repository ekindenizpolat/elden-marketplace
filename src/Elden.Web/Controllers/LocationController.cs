using Elden.Web.Helpers;
using Elden.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Nav'daki konum seçimi. Ana sayfa ile arama ayrışmaz: seçici ve aramanın il/ilçe süzgeci
/// aynı uca yazar.
/// </summary>
public class LocationController(LocationService locations) : Controller
{
    /// <summary>
    /// Seçimi yalnızca <b>geçici</b> olarak (oturum çerezine) yazar — profildeki adrese
    /// dokunmaz. Buradaki seçim "şu an nereye bakıyorum" demektir; "nerede oturuyorum"
    /// hesap sayfasında düzenlenir ve orada kalıcıdır.
    ///
    /// Oturum açmak gerekmez — ziyaretçi de şehrini seçip gezinebilmeli.
    /// </summary>
    [HttpPost("/konum")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Set(
        [FromForm(Name = "il")] string? city,
        [FromForm(Name = "ilce")] string? district,
        [FromForm(Name = "returnUrl")] string? returnUrl,
        CancellationToken cancellationToken)
    {
        var location = await locations.NormalizeAsync(city, district, cancellationToken);

        LocationCookie.Write(HttpContext, location);

        return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : Redirect("/");
    }

    /// <summary>
    /// Seçilen ilin ilçeleri. Seçici nav'da, yani her sayfada duruyor — 973 ilçeyi her
    /// yüklemede göndermek yerine il değişince buradan istenir. Liste zaten bellekte.
    /// </summary>
    [HttpGet("/konum/ilceler")]
    public async Task<IActionResult> Districts(
        [FromQuery(Name = "il")] string? city, CancellationToken cancellationToken)
    {
        var provinces = await locations.GetProvincesAsync(cancellationToken);
        var province = provinces.FirstOrDefault(p => p.Name == city);

        return Json(province?.Districts ?? []);
    }
}
