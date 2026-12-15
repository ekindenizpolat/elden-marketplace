using Elden.Web.Helpers;
using Elden.Web.Services;
using Microsoft.AspNetCore.RateLimiting;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Sepet ve satın alma. Satılan şey pazaryerinin kendi hizmetidir (ilan öne çıkarma);
/// ilanın konusu olan araba/telefon değil — o alışveriş alıcı ile satıcı arasında,
/// mesajlaşarak yürümeye devam eder.
/// </summary>
[Authorize]
public class CartController(
    CheckoutService checkout, DraftService drafts, AccountService accounts) : Controller
{
    private Guid UserId => User.RequireUserId();

    /// <summary>
    /// Hesap alanının sol sütunu. Ek ilan hakkı ve siparişlerim hesap ekranlarıdır —
    /// sütunsuz açıldıklarında kullanıcı gezinmeyi kaybediyordu. Sepet/ödeme akışı
    /// bilerek dışarıda: orası baştan sona yürüyen tek yönlü bir akış.
    /// </summary>
    private async Task SetProfileNavAsync(string active, CancellationToken cancellationToken) =>
        ViewData["ProfileNav"] = await accounts.GetNavAsync(UserId, active, cancellationToken);

    [HttpGet("/sepet")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View("Sepet", await checkout.GetCartAsync(UserId, cancellationToken));

    /// <summary>Bir ilan için satın alınabilecek hizmetler — "İlanlarım" satırından gelinir.</summary>
    [HttpGet("/ilanlarim/{id:guid}/hizmetler")]
    public async Task<IActionResult> Services(Guid id, CancellationToken cancellationToken)
    {
        var listing = await checkout.GetOwnListingAsync(UserId, id, cancellationToken);

        if (listing is null)
        {
            return NotFound();
        }

        return View("Hizmetler", new ListingServicesViewModel(
            listing.Id,
            listing.Title,
            listing.FeaturedUntil,
            // Yalnızca ilana uygulanabilen hizmetler; ek ilan hakkının yeri burası değil.
            await checkout.GetCatalogAsync(Models.ServiceKind.OneCikarma, cancellationToken)));
    }

    [HttpPost("/sepet/ekle")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(
        [FromForm] string code, [FromForm] Guid listingId, CancellationToken cancellationToken)
    {
        var result = await checkout.AddAsync(UserId, code, listingId, cancellationToken);

        Flash.From(TempData, result, "Hizmet sepetine eklendi.", "Eklenemedi.");

        // Eklenemedi ise sepete gitmenin anlamı yok — kullanıcı geldiği ekranda kalsın,
        // uyarıyı orada görsün.
        return Redirect(result.Succeeded ? "/sepet" : $"/ilanlarim/{listingId}/hizmetler");
    }

    /// <summary>Ek ilan hakkı satın alma ekranı — kota dolunca yayın akışından gelinir.</summary>
    [HttpGet("/ilan-hakki")]
    public async Task<IActionResult> ListingSlots(CancellationToken cancellationToken)
    {
        await SetProfileNavAsync(ProfileNav.ListingSlots, cancellationToken);

        var catalog = await checkout.GetCatalogAsync(Models.ServiceKind.EkIlanHakki, cancellationToken);
        var slot = catalog.FirstOrDefault();

        return slot is null
            ? NotFound()
            : View("IlanHakki", new ListingSlotViewModel(
                slot, await checkout.GetQuotaOverviewAsync(UserId, cancellationToken)));
    }

    [HttpPost("/ilan-hakki")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddListingSlot(
        [FromForm] string categorySlug, CancellationToken cancellationToken)
    {
        var result = await checkout.AddListingSlotAsync(UserId, categorySlug, cancellationToken);

        Flash.From(TempData, result, "Ek ilan hakkı sepetine eklendi.", "Eklenemedi.");

        return Redirect(result.Succeeded ? "/sepet" : "/ilan-hakki");
    }

    [HttpPost("/sepet/{id:guid}/kaldir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        await checkout.RemoveAsync(UserId, id, cancellationToken);

        return Redirect("/sepet");
    }

    // — fatura bilgisi —

    [HttpGet("/sepet/fatura")]
    public async Task<IActionResult> Billing(CancellationToken cancellationToken)
    {
        var profile = await checkout.GetBillingProfileAsync(UserId, cancellationToken);

        return View("Fatura", new BillingFormViewModel
        {
            Kind = profile?.Kind ?? Models.BillingKind.Bireysel,
            TaxNumber = profile?.TaxNumber ?? "",
            LegalName = profile?.LegalName ?? "",
            TaxOffice = profile?.TaxOffice,
            Address = profile?.Address ?? "",
            City = profile?.City ?? "",
            District = profile?.District,
            Provinces = await drafts.GetLocationsAsync(cancellationToken)
        });
    }

    [HttpPost("/sepet/fatura")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Billing(BillingFormViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await checkout.SaveBillingProfileAsync(UserId, form, cancellationToken);

            if (result.Succeeded)
            {
                Flash.Ok(TempData, "Fatura bilgilerin kaydedildi.");

                return Redirect("/sepet/odeme");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        form.Provinces = await drafts.GetLocationsAsync(cancellationToken);

        return View("Fatura", form);
    }

    // — ödeme —

    [HttpGet("/sepet/odeme")]
    public async Task<IActionResult> Checkout(CancellationToken cancellationToken)
    {
        var cart = await checkout.GetCartAsync(UserId, cancellationToken);

        if (cart.IsEmpty)
        {
            return Redirect("/sepet");
        }

        return View("Odeme", new CheckoutViewModel
        {
            Cart = cart,
            Billing = await checkout.GetBillingProfileAsync(UserId, cancellationToken),
            // Her form basımında yeni anahtar; aynı formun tekrar gönderimi aynı anahtarı taşır.
            Payment = new PaymentFormViewModel { IdempotencyKey = Guid.NewGuid().ToString("N") }
        });
    }

    [HttpPost("/sepet/odeme")]
    [EnableRateLimiting(RateLimitPolicies.Payment)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(PaymentFormViewModel payment, CancellationToken cancellationToken)
    {
        var cart = await checkout.GetCartAsync(UserId, cancellationToken);
        var billing = await checkout.GetBillingProfileAsync(UserId, cancellationToken);

        if (ModelState.IsValid && billing is not null)
        {
            var request = new PaymentRequest(
                payment.CardNumber, payment.HolderName,
                payment.ExpiryMonth, payment.ExpiryYear, payment.SecurityCode,
                cart.Total);

            var result = await checkout.PlaceOrderAsync(
                UserId, request, payment.IdempotencyKey, cancellationToken);

            if (result.Succeeded && result.Value is { } order)
            {
                return Redirect($"/sepet/tamam/{order.Id}");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        return View("Odeme", new CheckoutViewModel
        {
            Cart = cart,
            Billing = billing,
            // Kart bilgileri geri basılmaz: form yeniden doldurulur. Tekillik anahtarı ise
            // korunur — aynı denemenin tekrarı yeni bir tahsilat sayılmasın.
            Payment = new PaymentFormViewModel
            {
                HolderName = payment.HolderName,
                IdempotencyKey = payment.IdempotencyKey
            }
        });
    }

    /// <summary>
    /// Sipariş geçmişi. Satın alma sonrası fişe yalnızca o an ulaşılabiliyordu; sekme
    /// kapanınca kayıt görünmez oluyordu.
    /// </summary>
    [HttpGet("/siparislerim")]
    public async Task<IActionResult> Orders(CancellationToken cancellationToken)
    {
        await SetProfileNavAsync(ProfileNav.Orders, cancellationToken);

        return View("Siparislerim", await checkout.GetOrdersAsync(UserId, cancellationToken));
    }

    [HttpGet("/sepet/tamam/{id:guid}")]
    public async Task<IActionResult> Done(Guid id, CancellationToken cancellationToken)
    {
        var order = await checkout.GetOrderAsync(UserId, id, cancellationToken);

        return order is null ? NotFound() : View("Tamam", order);
    }
}
