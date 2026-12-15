using Elden.Web.Helpers;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.ViewComponents;

/// <summary>
/// Nav'daki konum seçici. Seçici, nav'ı gösteren sekiz ekranın hepsinde duruyor; verisini
/// kendi çektiği için denetleyicilerin hiçbiri il/ilçe listesi taşımak zorunda kalmıyor.
/// </summary>
public class LocationPickerViewComponent(LocationService locations) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var current = await locations.ResolveAsync(
            HttpContext.User.UserId(), LocationCookie.Read(HttpContext), HttpContext.RequestAborted);

        var provinces = await locations.GetProvincesAsync(HttpContext.RequestAborted);

        // Seçim yapıldıktan sonra kullanıcı bulunduğu sayfaya döner — arama sonucundaysa
        // süzgeçleri, ilan detayındaysa ilanı kaybetmez.
        var returnUrl = Request.Path + Request.QueryString;

        return View(new LocationPickerViewModel(current, provinces, returnUrl));
    }
}
