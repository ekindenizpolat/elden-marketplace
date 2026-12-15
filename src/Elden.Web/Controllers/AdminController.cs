using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Elden.Web.Controllers;

[Route("admin")]
[Authorize(AuthenticationSchemes = AdminAuthentication.Scheme)]
public class AdminController(
    AdminService admin,
    AdminErpService erp,
    ModerationService moderation,
    IOptions<AdminOptions> options) : Controller
{
    /// <summary>İşlem defterine yazılan yönetici adı — admin oturumu Identity kullanıcısı değil.</summary>
    private string AdminName => User.Identity?.Name ?? "yönetim";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "dashboard";
        return View("Index", await admin.GetDashboardAsync(cancellationToken));
    }

    [HttpGet("giris")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(string? returnUrl)
    {
        var current = await HttpContext.AuthenticateAsync(AdminAuthentication.Scheme);
        if (current.Succeeded)
        {
            return Redirect("/admin");
        }

        return View("Giris", new AdminLoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost("giris")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Authentication)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(AdminLoginViewModel form)
    {
        if (!ModelState.IsValid)
        {
            return View("Giris", form);
        }

        var configured = options.Value;
        if (!configured.IsConfigured)
        {
            ModelState.AddModelError(string.Empty, "Admin hesabı henüz yapılandırılmamış.");
            return View("Giris", form);
        }

        var usernameMatches = SecureEquals(form.Username.Trim(), configured.Username.Trim(), ignoreCase: true);
        var passwordMatches = SecureEquals(form.Password, configured.Password);

        if (!usernameMatches || !passwordMatches)
        {
            ModelState.AddModelError(string.Empty, "Kullanıcı adı veya şifre hatalı.");
            return View("Giris", form);
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, configured.Username),
            new Claim(ClaimTypes.Name, configured.Username),
            new Claim(ClaimTypes.Role, "Admin")
        };
        var identity = new ClaimsIdentity(claims, AdminAuthentication.Scheme);

        await HttpContext.SignInAsync(
            AdminAuthentication.Scheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = form.RememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(form.RememberMe ? 24 : 8)
            });

        return LocalRedirect(Url.IsLocalUrl(form.ReturnUrl) ? form.ReturnUrl! : "/admin");
    }

    [HttpPost("cikis")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AdminAuthentication.Scheme);
        return Redirect("/admin/giris");
    }

    // — gelir kalemleri —

    [HttpGet("hizmetler")]
    public async Task<IActionResult> Services(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "services";
        return View("Hizmetler", await admin.GetCatalogAsync(cancellationToken));
    }

    /// <summary>
    /// Katalog fiyatını günceller. Gelirin tek kaldıracı bu: platform kullanıcıların
    /// alışverişinden pay almadığı için ayarlanacak bir komisyon oranı yok.
    /// </summary>
    [HttpPost("hizmetler")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Services(
        ServicePriceFormViewModel form, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            var result = await admin.UpdateProductAsync(form, cancellationToken);

            TempData["AdminFlash"] = result.Succeeded
                ? "Hizmet güncellendi. Yeni fiyat yalnızca bundan sonraki satın almalara uygulanacak."
                : result.Errors.FirstOrDefault();
        }
        else
        {
            TempData["AdminFlash"] = ModelState.Values
                .SelectMany(state => state.Errors)
                .Select(error => error.ErrorMessage)
                .FirstOrDefault();
        }

        return Redirect("/admin/hizmetler");
    }

    [HttpGet("siparisler")]
    public async Task<IActionResult> Orders(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "orders";
        return View("Siparisler", await admin.GetOrdersAsync(cancellationToken));
    }

    [HttpGet("gelirler")]
    public async Task<IActionResult> Revenue(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "revenue";
        return View("Gelirler", await admin.GetRevenueAsync(cancellationToken));
    }

    // — ERP —

    [HttpGet("erp")]
    public async Task<IActionResult> Erp(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "erp";
        return View("Erp", await erp.GetAsync(cancellationToken));
    }

    /// <summary>
    /// Bekleyen faturaları elle gönderir. Arka plan işi 15 dakikada bir çalışıyor;
    /// denerken sonucu o kadar beklemek akışı takip edilemez hâle getiriyor.
    /// </summary>
    [HttpPost("erp/kuyruk")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DispatchErp(
        [FromForm] Guid? orderId, CancellationToken cancellationToken)
    {
        var result = await erp.DispatchAsync(orderId, cancellationToken);

        TempData["AdminFlash"] = result.Attempted == 0
            ? "Kuyrukta bekleyen fatura yok."
            : $"{result.Attempted} fatura denendi, {result.Sent} tanesi gönderildi."
              + (result.Failed > 0 ? $" {result.Failed} tanesi kuyrukta kaldı." : "");

        return Redirect("/admin/erp");
    }

    // — denetim: şikayetler —

    [HttpGet("sikayetler")]
    public async Task<IActionResult> Reports(
        [FromQuery(Name = "durum")] ReportStatus? status, CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "reports";

        return View("Sikayetler", await moderation.GetReportsAsync(status, cancellationToken));
    }

    [HttpPost("sikayetler/karar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveReport(
        AdminReportDecisionFormViewModel form, CancellationToken cancellationToken)
    {
        var result = await moderation.ResolveReportAsync(
            form.ReportId, form.Status, form.Note, AdminName, cancellationToken);

        TempData["AdminFlash"] = result.Succeeded
            ? "Şikayet güncellendi. Karar kapanıyorsa şikayetçiye bildirim gitti."
            : result.Errors.FirstOrDefault();

        return Redirect("/admin/sikayetler");
    }

    // — denetim: destek talepleri —

    [HttpGet("talepler")]
    public async Task<IActionResult> Tickets(
        [FromQuery(Name = "durum")] TicketStatus? status, CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "tickets";

        return View("Talepler", await moderation.GetTicketsAsync(status, cancellationToken));
    }

    [HttpGet("talepler/{id:guid}")]
    public async Task<IActionResult> Ticket(Guid id, CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "tickets";

        var ticket = await moderation.GetTicketAsync(id, cancellationToken);

        return ticket is null ? NotFound() : View("Talep", ticket);
    }

    [HttpPost("talepler/{id:guid}/yanit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnswerTicket(
        Guid id, AdminTicketReplyFormViewModel form, CancellationToken cancellationToken)
    {
        var result = await moderation.AnswerTicketAsync(
            id, form.Body, form.Close, AdminName, cancellationToken);

        TempData["AdminFlash"] = result.Succeeded
            ? (form.Close ? "Yanıt gönderildi, talep kapatıldı." : "Yanıt gönderildi.")
            : result.Errors.FirstOrDefault();

        return Redirect($"/admin/talepler/{id}");
    }

    // — denetim: ilanlar —

    [HttpGet("ilanlar")]
    public async Task<IActionResult> Listings(
        [FromQuery(Name = "q")] string? query,
        [FromQuery(Name = "durum")] ListingStatus? status,
        [FromQuery(Name = "sikayetli")] bool reported,
        CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "listings";

        return View("Ilanlar", await moderation.GetListingsAsync(
            query, status, reported, cancellationToken));
    }

    [HttpPost("ilanlar/kaldir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TakeDownListing(
        AdminListingActionFormViewModel form,
        [FromForm(Name = "geriDon")] string? returnUrl,
        CancellationToken cancellationToken)
    {
        var result = await moderation.TakeDownListingAsync(
            form.ListingId, form.Note, AdminName, cancellationToken);

        TempData["AdminFlash"] = result.Succeeded
            ? "İlan yayından kaldırıldı ve satıcıya gerekçesiyle bildirildi."
            : result.Errors.FirstOrDefault();

        return Back(returnUrl, "/admin/ilanlar");
    }

    [HttpPost("ilanlar/geri-al")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreListing(
        AdminListingActionFormViewModel form,
        [FromForm(Name = "geriDon")] string? returnUrl,
        CancellationToken cancellationToken)
    {
        var result = await moderation.RestoreListingAsync(
            form.ListingId, form.Note, AdminName, cancellationToken);

        TempData["AdminFlash"] = result.Succeeded
            ? "Karar geri alındı. İlanı yayına satıcı kendi ekranından çıkarır."
            : result.Errors.FirstOrDefault();

        return Back(returnUrl, "/admin/ilanlar");
    }

    // — denetim: kullanıcılar —

    [HttpGet("kullanicilar")]
    public async Task<IActionResult> Users(
        [FromQuery(Name = "q")] string? query,
        [FromQuery(Name = "f")] string? filter,
        CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "users";

        return View("Kullanicilar", await moderation.GetUsersAsync(query, filter, cancellationToken));
    }

    /// <summary>Adı <c>User</c> olamaz: <c>ControllerBase.User</c> oturumu taşıyor.</summary>
    [HttpGet("kullanicilar/{id:guid}")]
    public async Task<IActionResult> UserDetail(Guid id, CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "users";

        var user = await moderation.GetUserAsync(id, cancellationToken);

        return user is null ? NotFound() : View("Kullanici", user);
    }

    [HttpPost("kullanicilar/{id:guid}/aski")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ban(
        Guid id, AdminBanFormViewModel form, CancellationToken cancellationToken)
    {
        var result = ModelState.IsValid
            ? await moderation.BanAsync(
                id, form.Reason, form.Days, form.InternalNote, AdminName, cancellationToken)
            : Result.Failure(ModelState.Values
                .SelectMany(state => state.Errors)
                .Select(error => error.ErrorMessage)
                .FirstOrDefault() ?? "Form eksik.");

        TempData["AdminFlash"] = result.Succeeded
            ? "Hesap askıya alındı. Kullanıcı gerekçeyi bildirimde ve giriş ekranında görecek."
            : result.Errors.FirstOrDefault();

        return Redirect($"/admin/kullanicilar/{id}");
    }

    [HttpPost("kullanicilar/{id:guid}/aski-kaldir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LiftBan(Guid id, CancellationToken cancellationToken)
    {
        var result = await moderation.LiftBanAsync(id, AdminName, cancellationToken);

        TempData["AdminFlash"] = result.Succeeded
            ? "Askı kaldırıldı, kullanıcıya bildirildi."
            : result.Errors.FirstOrDefault();

        return Redirect($"/admin/kullanicilar/{id}");
    }

    [HttpPost("kullanicilar/{id:guid}/mesaj")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MessageUser(
        Guid id, AdminMessageFormViewModel form, CancellationToken cancellationToken)
    {
        var result = ModelState.IsValid
            ? await moderation.MessageUserAsync(id, form.Title, form.Body, AdminName, cancellationToken)
            : Result.Failure("Başlık ve mesaj gerekli.");

        TempData["AdminFlash"] = result.Succeeded
            ? "Mesaj kullanıcının bildirimlerine düştü."
            : result.Errors.FirstOrDefault();

        return Redirect($"/admin/kullanicilar/{id}");
    }

    // — işlem defteri —

    [HttpGet("islemler")]
    public async Task<IActionResult> Actions(CancellationToken cancellationToken)
    {
        ViewData["AdminSection"] = "actions";

        return View("Islemler", await moderation.GetActionsAsync(cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Üst menüdeki bekleyen iş rozetleri her sayfada görünür; tek tek eylemlerin taşıması
    /// yerine burada bir kez okunur.
    /// </summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            ViewData["Moderation"] = await moderation.GetSummaryAsync(context.HttpContext.RequestAborted);
        }

        await next();
    }

    /// <summary>Aksiyon hangi listeden geldiyse oraya döner — açık süzgeç kaybolmasın.</summary>
    private IActionResult Back(string? returnUrl, string fallback) =>
        Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : fallback);

    private static bool SecureEquals(string actual, string expected, bool ignoreCase = false)
    {
        if (ignoreCase)
        {
            actual = actual.ToUpperInvariant();
            expected = expected.ToUpperInvariant();
        }

        var actualBytes = Encoding.UTF8.GetBytes(actual);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);

        return actualBytes.Length == expectedBytes.Length
               && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}
