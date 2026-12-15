using Elden.Web.Helpers;
using Elden.Web.Hubs;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Elden.Web.Controllers;

/// <summary>İlanlarım paneli (1j): sekmeli liste + satır aksiyonları.</summary>
[Authorize]
public class MyListingsController(
    MyListingService myListings, AccountService accounts, IHubContext<ChatHub> hub) : Controller
{
    private Guid SellerId => User.RequireUserId();

    [HttpGet("/ilanlarim")]
    public async Task<IActionResult> Index([FromQuery(Name = "durum")] string? tab, CancellationToken cancellationToken)
    {
        var model = await myListings.GetAsync(SellerId, ReadTab(tab), cancellationToken);

        // Hesap ekranlarının ortak sol sütunu — sayfa değişince gezinme yerinde kalır.
        ViewData["ProfileNav"] = await accounts.GetNavAsync(SellerId, ProfileNav.Listings, cancellationToken);

        return View("Ilanlarim", model);
    }

    [HttpPost("/ilanlarim/{id:guid}/satildi")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkSold(Guid id, [FromForm] string? durum, CancellationToken cancellationToken)
    {
        var result = await myListings.MarkSoldAsync(SellerId, id, cancellationToken);

        await AnnounceAsync(result, cancellationToken);

        return Done(result, "İlan satıldı olarak işaretlendi. Hayırlı olsun!", durum);
    }

    [HttpPost("/ilanlarim/{id:guid}/kaldir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unpublish(Guid id, [FromForm] string? durum, CancellationToken cancellationToken) =>
        Done(await myListings.UnpublishAsync(SellerId, id, cancellationToken), "İlan yayından kaldırıldı.", durum);

    [HttpPost("/ilanlarim/{id:guid}/yayinla")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Republish(Guid id, [FromForm] string? durum, CancellationToken cancellationToken)
    {
        var result = await myListings.RepublishAsync(SellerId, id, cancellationToken);

        await AnnounceAsync(result, cancellationToken);

        return Done(result, "İlanın tekrar yayında.", durum);
    }

    // /ilanlarim/{id}/one-cikar kaldırıldı: ticaret akışından önce kalmış ücretsiz uçtu.
    // Hiçbir ekran ona bağlanmıyordu ama rota açıktı — sıralamada öne geçmek satılan bir
    // hizmetken (ONE-CIKAR-*) tek istekle ve sınırsız kez bedavaya alınabiliyordu.
    // Öne çıkarma artık yalnızca /ilanlarim/{id}/hizmetler üzerinden satın alınır.

    /// <summary>
    /// Durum değişince sohbete düşen sistem mesajını gruba yayınlar — sohbeti açık olan
    /// alıcı ilanın satıldığını sayfayı yenilemeden görür.
    /// </summary>
    private async Task AnnounceAsync(
        Result<IReadOnlyList<PostedSystemMessage>> result, CancellationToken cancellationToken)
    {
        foreach (var posted in result.Value ?? [])
        {
            await hub.Clients.Group(ChatHub.GroupName(posted.ConversationId)).SendAsync(
                "message", ChatHub.MessagePayload(posted.ConversationId, posted.Message), cancellationToken);
        }
    }

    /// <summary>Aksiyon hangi sekmeden geldiyse oraya döner; sekme formda gizli alan olarak taşınır.</summary>
    private IActionResult Done(Result result, string successMessage, string? tab)
    {
        Flash.From(TempData, result, successMessage, "İşlem tamamlanamadı.");

        return Redirect(string.IsNullOrEmpty(tab) ? "/ilanlarim" : $"/ilanlarim?durum={Uri.EscapeDataString(tab)}");
    }

    private static ListingStatus ReadTab(string? tab) => tab switch
    {
        "taslak" => ListingStatus.Taslak,
        "satildi" => ListingStatus.Satildi,
        "suresi-doldu" => ListingStatus.SuresiDoldu,
        // Yönetimin kaldırdığı ilanlar da satıcının kendi ekranında görünür: gerekçesini
        // okumadan düzeltemez, göremediği ilanın kaldırıldığını da anlayamaz.
        "reddedildi" => ListingStatus.Reddedildi,
        _ => ListingStatus.Yayinda
    };
}
