using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Controllers;

/// <summary>
/// İlan verme akışı (1f): fotoğraflar → detaylar → fiyat &amp; konum.
/// Aynı akış <c>?ilan={id}</c> (GET) / <c>listingId</c> (form) ile yayındaki bir ilanı da düzenler.
/// </summary>
[Authorize]
public class IlanVerController(DraftService drafts, SuggestionService suggestions, EldenDbContext db) : Controller
{
    private Guid SellerId => User.RequireUserId();

    [HttpGet("/ilan-ver")]
    public async Task<IActionResult> Photos([FromQuery(Name = "ilan")] Guid? listingId, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetOrCreateDraftAsync(SellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return NotFound();
        }

        return View("Fotograflar", new DraftStepViewModel { Step = 1, Draft = draft, EditingId = listingId });
    }

    [HttpGet("/ilan-ver/detaylar")]
    public async Task<IActionResult> Details([FromQuery(Name = "ilan")] Guid? listingId, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetOrCreateDraftAsync(SellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return NotFound();
        }

        return View("Detaylar", await BuildDetailsModelAsync(draft, listingId, cancellationToken));
    }

    [HttpPost("/ilan-ver/detaylar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Details(DraftDetailsForm form, CancellationToken cancellationToken)
    {
        var categoryFields = ReadCategoryFields();
        var isCarForm = categoryFields.ContainsKey("car.brand");
        var completedPanels = categoryFields.Count(field =>
            field.Key.StartsWith("car.panel.", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(field.Value));
        string? Chosen(string key) => categoryFields.GetValueOrDefault(key) == DraftFields.Other
            ? categoryFields.GetValueOrDefault(DraftFields.OtherFieldName(key))
            : categoryFields.GetValueOrDefault(key);

        var submittedCategorySlug = form.CategoryId is { } submittedCategoryId
            ? await db.Categories
                .Where(category => category.Id == submittedCategoryId)
                .Select(category => category.Slug)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var missingComputerFields = new List<string>();
        if (submittedCategorySlug == CategorySlugs.ComputerComponents)
        {
            RequireComputerField("computer.type", "Bir bileşen türü seç.");
            RequireComputerField("computer.brand", "Bir marka seç.");
            RequireComputerField("computer.warranty", "Garanti durumunu seç.");
        }
        else if (submittedCategorySlug is CategorySlugs.DesktopComputers or CategorySlugs.LaptopComputers)
        {
            RequireComputerField("computer.brand", "Bir marka seç.");
            RequireComputerField("computer.ram", "RAM kapasitesini seç.");
            RequireComputerField("computer.screen", "Ekran boyutunu seç.");
            RequireComputerField("computer.warranty", "Garanti durumunu seç.");
        }

        void RequireComputerField(string key, string error)
        {
            if (string.IsNullOrWhiteSpace(Chosen(key)))
            {
                missingComputerFields.Add(error);
            }
        }

        var trimRequired = isCarForm && drafts.GetCarCatalog()
            .TrimsFor(Chosen("car.brand"), Chosen("car.series"), Chosen("car.model")).Count > 0;
        var trimMissing = trimRequired && string.IsNullOrWhiteSpace(Chosen("car.trim"));

        if (ModelState.IsValid)
        {
            var result = await drafts.SaveDetailsAsync(
                SellerId, form.Title, form.CategoryId, form.Condition, form.Description,
                categoryFields, form.ListingId, cancellationToken);

            if (result.Succeeded)
            {
                if ((!isCarForm || (completedPanels == 13 && !trimMissing))
                    && missingComputerFields.Count == 0)
                {
                    return Redirect(StepUrl("/ilan-ver/fiyat", form.ListingId));
                }

                if (completedPanels != 13)
                {
                    ModelState.AddModelError(string.Empty, "Araç şemasındaki 13 parçanın durumunu da seç.");
                }

                if (trimMissing)
                {
                    ModelState.AddModelError(string.Empty, "Seçtiğin araç için bir donanım paketi seç.");
                }

                foreach (var error in missingComputerFields)
                {
                    ModelState.AddModelError(string.Empty, error);
                }
            }
            else
            {
                AddErrors(result);
            }
        }

        var draft = await drafts.GetOrCreateDraftAsync(SellerId, form.ListingId, cancellationToken);

        if (draft is null)
        {
            return NotFound();
        }

        return View("Detaylar", await BuildDetailsModelAsync(draft, form.ListingId, cancellationToken));
    }

    [HttpGet("/ilan-ver/fiyat")]
    public async Task<IActionResult> Pricing([FromQuery(Name = "ilan")] Guid? listingId, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetOrCreateDraftAsync(SellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return NotFound();
        }

        return View("Fiyat", await BuildPricingModelAsync(draft, listingId, cancellationToken));
    }

    [HttpPost("/ilan-ver/fiyat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pricing(DraftPricingForm form, CancellationToken cancellationToken)
    {
        CategoryQuotaDto? quotaBlock = null;

        if (ModelState.IsValid)
        {
            var saved = await drafts.SavePricingAsync(
                SellerId, form.Price, form.IsNegotiable, form.Delivery, form.City, form.District,
                listingId: form.ListingId, cancellationToken: cancellationToken);

            if (saved.Succeeded)
            {
                var published = await drafts.PublishAsync(SellerId, form.ListingId, cancellationToken);

                if (published.Succeeded && published.Value is { } listing)
                {
                    return Redirect($"/ilan/{listing.Slug}-{listing.Id}");
                }

                AddErrors(published);

                // Kota engeli tek başına çıkmaz sayfada: kullanıcının ek hak alacak bir yeri olmalı.
                quotaBlock = await drafts.GetQuotaBlockAsync(SellerId, form.ListingId, cancellationToken);
            }
            else
            {
                AddErrors(saved);
            }
        }

        var draft = await drafts.GetOrCreateDraftAsync(SellerId, form.ListingId, cancellationToken);

        if (draft is null)
        {
            return NotFound();
        }

        var model = await BuildPricingModelAsync(draft, form.ListingId, cancellationToken);
        model.QuotaBlock = quotaBlock;

        return View("Fiyat", model);
    }

    /// <summary>Adımlar arası otomatik taslak kaydı — sayfadan ayrılmadan, sessizce.</summary>
    [HttpPost("/ilan-ver/taslak")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDraft(DraftDetailsForm form, CancellationToken cancellationToken)
    {
        // Ara kayıtlar eksik veriyi kabul eder; zorunluluklar yalnızca "Devam et"te denetlenir.
        var saved = await drafts.SaveDetailsAsync(
            SellerId, form.Title, form.CategoryId, form.Condition, form.Description,
            ReadCategoryFields(), form.ListingId, cancellationToken);

        return saved.Succeeded
            ? Json(new { saved = true })
            : BadRequest(new { error = saved.Errors.FirstOrDefault() ?? "Taslak kaydedilemedi." });
    }

    /// <summary>Yeni ilan akışındaki açık taslağı ve yüklenmiş fotoğraflarını kalıcı olarak siler.</summary>
    [HttpPost("/ilan-ver/taslak/sil")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDraft([FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        var deleted = await drafts.DeleteDraftAsync(SellerId, listingId, cancellationToken);

        return deleted.Succeeded
            ? Json(new { deleted = true, redirectUrl = "/" })
            : BadRequest(new { error = deleted.Errors.FirstOrDefault() ?? "Taslak silinemedi." });
    }

    /// <summary>3. adımın otomatik kaydı — fiyat ve konum alanları kendi ucuna yazar.</summary>
    [HttpPost("/ilan-ver/taslak/fiyat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePricingDraft(DraftPricingForm form, CancellationToken cancellationToken)
    {
        var saved = await drafts.SavePricingAsync(
            SellerId, form.Price, form.IsNegotiable, form.Delivery, form.City, form.District,
            listingId: form.ListingId, cancellationToken: cancellationToken);

        // Ara kayıt eksik veriyi kabul eder ama geçersiz veriyi değil (ör. listede olmayan
        // ilçe): "kaydedildi" demek yanlış olur.
        return saved.Succeeded
            ? Json(new { saved = true })
            : BadRequest(new { error = saved.Errors.FirstOrDefault() });
    }

    [HttpPost("/ilan-ver/foto")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> AddPhoto(IFormFile? file, [FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Dosya gelmedi." });
        }

        await using var stream = file.OpenReadStream();
        var result = await drafts.AddPhotoAsync(SellerId, stream, file.FileName, listingId, cancellationToken);

        if (!result.Succeeded || result.Value is null)
        {
            return BadRequest(new { error = result.Errors.FirstOrDefault() ?? "Fotoğraf eklenemedi." });
        }

        return Json(result.Value);
    }

    [HttpPost("/ilan-ver/foto/{photoId:guid}/sil")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemovePhoto(Guid photoId, [FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        var result = await drafts.RemovePhotoAsync(SellerId, photoId, listingId, cancellationToken);

        return result.Succeeded ? Json(new { removed = true }) : BadRequest(new { error = result.Errors.FirstOrDefault() });
    }

    [HttpPost("/ilan-ver/foto/sira")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReorderPhotos([FromForm] List<Guid> ids, [FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        var result = await drafts.ReorderPhotosAsync(SellerId, ids, listingId, cancellationToken);

        return result.Succeeded ? Json(new { ordered = true }) : BadRequest(new { error = result.Errors.FirstOrDefault() });
    }

    /// <summary>
    /// "Açıklama öner" (2. adım). Taslak önce kaydedilir (istemci öyle çağırır), öneri
    /// kaydedilmiş künyeye bakar. Modele ulaşılamazsa yalnızca hata döner — metin uydurulmaz.
    /// </summary>
    [HttpPost("/ilan-ver/oneri/aciklama")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimitPolicies.Suggestions)]
    public async Task<IActionResult> SuggestDescription(
        [FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        var result = await suggestions.SuggestDescriptionAsync(SellerId, listingId, cancellationToken);

        return result.Succeeded && result.Value is { } suggestion
            ? Json(suggestion)
            : BadRequest(new { error = result.Errors.FirstOrDefault() ?? "Öneri alınamadı." });
    }

    /// <summary>"Fiyat öner" (3. adım). Aralık veritabanından, aralık içindeki nokta modelden.</summary>
    [HttpPost("/ilan-ver/oneri/fiyat")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimitPolicies.Suggestions)]
    public async Task<IActionResult> SuggestPrice([FromForm] Guid? listingId, CancellationToken cancellationToken)
    {
        var result = await suggestions.SuggestPriceAsync(SellerId, listingId, cancellationToken);

        return result.Succeeded && result.Value is { } suggestion
            ? Json(suggestion)
            : BadRequest(new { error = result.Errors.FirstOrDefault() ?? "Öneri alınamadı." });
    }

    /// <summary>Düzenleme modunda adım adresleri ?ilan= taşır — akış hedefini kaybetmez.</summary>
    private static string StepUrl(string path, Guid? listingId) =>
        listingId is { } id ? $"{path}?ilan={id}" : path;

    private async Task<DraftStepViewModel> BuildDetailsModelAsync(
        ListingDraftDto draft, Guid? listingId, CancellationToken cancellationToken)
    {
        var rows = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Slug)
            .Select(c => new { c.Id, c.Name, c.Slug })
            .ToListAsync(cancellationToken);

        // Derinlik slug yolundaki bölü sayısı — bellekte hesaplanır, SQL'e çevrilemez.
        var categories = rows
            .Select(c => new CategoryOption(c.Name, c.Slug, c.Slug.Count(ch => ch == '/')))
            .ToList();

        // Marka → model eşlemesi yalnızca telefon dalında gerekir; katalog istek başına
        // bir kez okunur, alan tanımları da aynı örneği kullanır.
        var selectedCategorySlug = draft.CategoryPath.LastOrDefault()?.Slug;
        var isPhoneCategory = selectedCategorySlug == CategorySlugs.Phones
            || selectedCategorySlug?.StartsWith(CategorySlugs.Phones + "/", StringComparison.Ordinal) == true;
        var phoneModels = isPhoneCategory
            ? (await drafts.GetPhoneCatalogAsync(cancellationToken)).ModelsByBrand
            : new Dictionary<string, IReadOnlyList<string>>();

        var carCatalog = draft.CategoryPath.LastOrDefault()?.Slug == CategorySlugs.Cars
            ? drafts.GetCarCatalog()
            : null;

        return new DraftStepViewModel
        {
            Step = 2,
            Draft = draft,
            EditingId = listingId,
            Categories = categories,
            CategoryIds = rows.ToDictionary(c => c.Slug, c => c.Id),
            PhoneModels = phoneModels,
            CarSeries = carCatalog?.SeriesByBrand
                ?? new Dictionary<string, IReadOnlyList<string>>(),
            CarModels = carCatalog?.ModelsByBrandAndSeries
                ?? new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>(),
            CarTrims = carCatalog?.TrimsByBrandSeriesAndModel
                ?? new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>>()
        };
    }

    private async Task<DraftStepViewModel> BuildPricingModelAsync(
        ListingDraftDto draft, Guid? listingId, CancellationToken cancellationToken) =>
        new()
        {
            Step = 3,
            Draft = draft,
            EditingId = listingId,
            Provinces = await drafts.GetLocationsAsync(cancellationToken)
        };

    /// <summary>Kategoriye özel alanlar "alan.ad" biçiminde gelir; toplu okunur.</summary>
    private Dictionary<string, string?> ReadCategoryFields() =>
        Request.Form
            .Where(entry => entry.Key.StartsWith("car.", StringComparison.Ordinal)
                            || entry.Key.StartsWith("phone.", StringComparison.Ordinal)
                            || entry.Key.StartsWith("computer.", StringComparison.Ordinal))
            .ToDictionary(entry => entry.Key, entry => (string?)entry.Value.LastOrDefault());

    private void AddErrors(Result result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }
    }
}
