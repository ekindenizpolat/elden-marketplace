using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Kullanıcının yönetimle yazışması: şikayet gönderme (/sikayet) ve destek talepleri
/// (/destek). İkisi de aynı denetleyicide çünkü ikisi de "yönetime yaz" akışı — biri
/// başkası hakkında, öbürü kendi derdi hakkında.
/// </summary>
[Authorize]
public class SupportController(
    SupportService support, ReportService reports, AccountService accounts) : Controller
{
    private Guid UserId => User.RequireUserId();

    // — şikayet —

    /// <summary>
    /// Şikayet formu. Hedef adresten gelir: ilan detayındaki ve satıcı profilindeki
    /// "Şikayet et" bağlantıları buraya bakar.
    /// </summary>
    [HttpGet("/sikayet")]
    public async Task<IActionResult> Report(
        [FromQuery(Name = "ilan")] Guid? listingId,
        [FromQuery(Name = "kullanici")] Guid? userId,
        [FromQuery(Name = "d")] string? returnUrl,
        CancellationToken cancellationToken)
    {
        if (listingId is null && userId is null)
        {
            return NotFound();
        }

        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("Sikayet", new ReportFormViewModel
        {
            TargetType = listingId is null ? ReportTargetType.Kullanici : ReportTargetType.Ilan,
            ListingId = listingId,
            TargetUserId = userId,
            ReturnUrl = returnUrl
        });
    }

    [HttpPost("/sikayet")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Report(ReportFormViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = form.TargetType == ReportTargetType.Ilan && form.ListingId is { } listingId
                ? await reports.ReportListingAsync(
                    UserId, listingId, form.Reason!.Value, form.Description, cancellationToken)
                : form.TargetUserId is { } targetId
                    ? await reports.ReportUserAsync(
                        UserId, targetId, form.Reason!.Value, form.Description, cancellationToken)
                    : Result.Failure("Şikayet edilecek hedef bulunamadı.");

            if (result.Succeeded)
            {
                Flash.Ok(TempData,
                    "Şikayetin bize ulaştı. İncelenip sonuçlandığında bildirim göndereceğiz.");

                return Redirect(Url.IsLocalUrl(form.ReturnUrl) ? form.ReturnUrl! : "/destek");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("Sikayet", form);
    }

    // — destek talepleri —

    [HttpGet("/destek")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("Destek", await support.GetMineAsync(UserId, cancellationToken));
    }

    [HttpGet("/destek/yeni")]
    public async Task<IActionResult> New(
        [FromQuery(Name = "ilan")] Guid? listingId, CancellationToken cancellationToken)
    {
        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("YeniTalep", new TicketFormViewModel
        {
            ListingId = listingId,
            Topic = listingId is null ? TicketTopic.Hesap : TicketTopic.Ilan
        });
    }

    [HttpPost("/destek/yeni")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> New(TicketFormViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await support.OpenAsync(UserId, form, cancellationToken);

            if (result.Succeeded && result.Value is { } ticketId)
            {
                Flash.Ok(TempData, "Talebin açıldı. Yanıtladığımızda bildirim göndereceğiz.");

                return Redirect($"/destek/{ticketId}");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("YeniTalep", form);
    }

    [HttpGet("/destek/{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken cancellationToken)
    {
        var ticket = await support.GetAsync(UserId, id, cancellationToken);

        if (ticket is null)
        {
            return NotFound();
        }

        await SetNavAsync(ProfileNav.Support, cancellationToken);

        return View("Talep", ticket);
    }

    [HttpPost("/destek/{id:guid}/yanit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(
        Guid id, TicketReplyFormViewModel form, CancellationToken cancellationToken)
    {
        var result = await support.ReplyAsync(UserId, id, form.Body, cancellationToken);

        Flash.From(TempData, result, "Mesajın gönderildi.", "Mesaj gönderilemedi.");

        return Redirect($"/destek/{id}");
    }

    [HttpPost("/destek/{id:guid}/kapat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
    {
        var result = await support.CloseAsync(UserId, id, cancellationToken);

        Flash.From(TempData, result, "Talep kapatıldı.", "Talep kapatılamadı.");

        return Redirect($"/destek/{id}");
    }

    private async Task SetNavAsync(string active, CancellationToken cancellationToken) =>
        ViewData["ProfileNav"] = await accounts.GetNavAsync(UserId, active, cancellationToken);
}
