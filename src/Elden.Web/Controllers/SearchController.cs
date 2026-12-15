using Elden.Web.Formatting;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Elden.Web.Data;

namespace Elden.Web.Controllers;

/// <summary>Arama (1b). Bütün filtreler query string'de — sonuç paylaşılabilir, geri tuşu çalışır.</summary>
public class SearchController(
    SearchService search,
    FavoriteService favorites,
    LocationService locations,
    EldenDbContext db) : Controller
{
    [HttpGet("/ara/oneriler")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Suggestions(
        [FromQuery(Name = "q")] string? text,
        CancellationToken cancellationToken)
    {
        var suggestions = await search.GetSuggestionsAsync(text, cancellationToken: cancellationToken);
        return Json(suggestions);
    }

    [HttpGet("/ara")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "q")] string? text,
        [FromQuery(Name = "kategori")] string? category,
        [FromQuery(Name = "konum")] List<string>? places,
        [FromQuery(Name = "il")] string? city,
        [FromQuery(Name = "ilce")] string? district,
        [FromQuery(Name = "_il")] string? addCity,
        [FromQuery(Name = "_ilce")] string? addDistrict,
        [FromQuery(Name = "min")] decimal? minPrice,
        [FromQuery(Name = "max")] decimal? maxPrice,
        [FromQuery(Name = "durum")] List<ListingCondition>? conditions,
        [FromQuery(Name = "km")] double? distanceKm,
        [FromQuery(Name = "puan")] decimal? minSellerRating,
        [FromQuery(Name = "bireysel")] bool individualOnly,
        [FromQuery(Name = "ilantarihi")] int? recentDays,
        [FromQuery(Name = "sirala")] ListingSort sort,
        [FromQuery(Name = "gorunum")] string? view,
        [FromQuery(Name = "sayfa")] int page,
        [FromQuery(Name = "marka")] List<string>? brands,
        [FromQuery(Name = "model")] List<string>? models,
        [FromQuery(Name = "seri")] List<string>? carSeries,
        [FromQuery(Name = "donanim")] List<string>? carTrims,
        [FromQuery(Name = "kasa")] List<string>? bodyTypes,
        [FromQuery(Name = "renk")] List<string>? colors,
        [FromQuery(Name = "plaka")] List<string>? plateTypes,
        [FromQuery(Name = "depolama")] List<int>? storage,
        [FromQuery(Name = "batarya")] int? minBattery,
        [FromQuery(Name = "5g")] bool only5g,
        [FromQuery(Name = "yilmin")] int? minYear,
        [FromQuery(Name = "yilmax")] int? maxYear,
        [FromQuery(Name = "kilometremin")] int? minKm,
        [FromQuery(Name = "kilometre")] int? maxKm,
        [FromQuery(Name = "yakit")] List<FuelType>? fuels,
        [FromQuery(Name = "benzinlpg")] bool petrolLpg,
        [FromQuery(Name = "vites")] List<TransmissionType>? transmissions,
        [FromQuery(Name = "hasarsiz")] bool noDamage,
        [FromQuery(Name = "agirhasar")] List<bool>? heavyDamageOptions,
        [FromQuery(Name = "ram")] List<int>? ram,
        [FromQuery(Name = "ekran")] List<decimal>? screenSizes,
        [FromQuery(Name = "bilesenturu")] List<string>? partTypes,
        [FromQuery(Name = "garanti")] List<bool>? computerWarrantyOptions,
        CancellationToken cancellationToken)
    {
        // Süzgeç sütunundaki "Ekle" satırı: seçili listeye yenisini katıp adresi düzeltir.
        // Yönlendirme, adresin her zaman seçimin birebir karşılığı kalmasını sağlar.
        if (!string.IsNullOrWhiteSpace(addCity))
        {
            var added = new UserLocation(addCity, addDistrict).ToQueryValue();
            var merged = (places ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();

            if (!merged.Contains(added, StringComparer.Ordinal))
            {
                merged.Add(added);
            }

            return Redirect(SearchUrl.Build(new SearchViewModel
            {
                Text = text,
                CategorySlug = category,
                Locations = merged.Select(UserLocation.Parse).OfType<UserLocation>().ToList()
            }));
        }

        var selected = await ResolveLocationsAsync(places, city, district, cancellationToken);

        var model = new SearchViewModel
        {
            Text = text,
            CategorySlug = category,
            Locations = selected,
            // "tumu" adreste açıkça yazılmışsa bayrak kalkar ve üretilen adreslere geri
            // yazılır. Boş konum listesiyle karıştırılamaz: adreste konum olmaması
            // "kayıtlı konumumu uygula" demek, bu ise "hiçbir konum uygulama".
            // Eski ?il=tumu adresleri de kabul edilir.
            Nationwide = (places ?? []).Any(p => string.Equals(p, UserLocation.NationwideKey, StringComparison.OrdinalIgnoreCase))
                || string.Equals(city, UserLocation.NationwideKey, StringComparison.OrdinalIgnoreCase),
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            // Otomobilin durumu hasar, boya ve km alanlarından okunur; genel ürün durumu uygulanmaz.
            Conditions = SearchService.FacetKindOf(category) == SearchFacetKind.Car ? [] : conditions ?? [],
            // Kaydırıcının sıfırı "sınır yok" demek — 0 km'lik bir çevre değil.
            DistanceKm = distanceKm is > 0 ? distanceKm : null,
            MinSellerRating = minSellerRating,
            IndividualOnly = individualOnly,
            RecentDays = recentDays is 1 or 3 or 7 or 15 ? recentDays : null,
            Sort = sort,
            View = view == "liste" ? "liste" : "izgara",
            Page = page < 1 ? 1 : page,
            Category = new CategoryFilters(
                brands is { Count: > 0 } ? brands : null,
                models is { Count: > 0 } ? models : null,
                bodyTypes is { Count: > 0 } ? bodyTypes : null,
                colors is { Count: > 0 } ? colors : null,
                plateTypes is { Count: > 0 }
                    ? plateTypes.Where(value => value is "tr" or "yabanci").Distinct().ToList()
                    : null,
                storage is { Count: > 0 } ? storage : null,
                minBattery,
                only5g,
                minYear,
                maxYear,
                minKm,
                maxKm,
                fuels is { Count: > 0 } ? fuels : null,
                petrolLpg,
                transmissions is { Count: > 0 } ? transmissions : null,
                noDamage,
                heavyDamageOptions is { Count: 1 } ? heavyDamageOptions[0] : null,
                ram is { Count: > 0 } ? ram.Where(value => value > 0).Distinct().ToList() : null,
                screenSizes is { Count: > 0 }
                    ? screenSizes.Where(value => value > 0).Distinct().ToList()
                    : null,
                partTypes is { Count: > 0 }
                    ? partTypes.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().ToList()
                    : null,
                computerWarrantyOptions is { Count: 1 } ? computerWarrantyOptions[0] : null,
                carSeries is { Count: > 0 } ? carSeries : null,
                carTrims is { Count: > 0 } ? carTrims : null)
        };

        // Mesafe ölçümünün merkezi seçili ilin merkezidir; konum yoksa merkez de yok
        // (sabit bir noktadan ölçmek her ilde yanlış sonuç verirdi).
        // Mesafe yalnızca tek konum seçiliyken ölçülebilir; birden çoğunda merkez belirsiz.
        var centre = model.SingleLocation is { } single
            ? await locations.GetCentreAsync(single, cancellationToken)
            : null;

        model.Results = await search.SearchAsync(
            model, centre?.Latitude, centre?.Longitude, cancellationToken: cancellationToken);

        model.Provinces = await locations.GetProvincesAsync(cancellationToken);
        model.Categories = await LoadCategoriesAsync(cancellationToken);
        model.Facets = await search.GetFacetsAsync(
            model.CategorySlug,
            model.Category.Brands,
            model.Category.Models,
            model.Category.CarSeries,
            cancellationToken);
        model.ActiveChips = BuildChips(model);
        BuildCategoryNavigation(model);

        // Kartlardaki kalplerin dolu çizilmesi için — partial'lar ViewData'dan okur.
        if (User.UserId() is { } userId)
        {
            ViewData["FavoriteIds"] = await favorites.GetFavoriteIdsAsync(userId, cancellationToken);
        }

        return View("Ara", model);
    }

    /// <summary>
    /// Aramanın konumları. Adreste konum varsa onlar geçerlidir; yoksa kullanıcının kayıtlı
    /// konumu uygulanır ("/ara" kendi şehrinde açılsın).
    ///
    /// Süzgeçten yapılan seçim <b>geçicidir</b>: yalnızca oturum çerezine yazılır, profildeki
    /// adres değişmez. Tek konum seçiliyken de öyle — bir aramada İzmir'e bakmak orada
    /// oturmaya başlamak değil. Kalıcı konum hesap sayfasında düzenlenir.
    ///
    /// Çerez yine de tazelenir ki nav'daki seçici aramayla aynı yeri göstersin.
    /// Eski <c>?il=&amp;ilce=</c> adresleri de okunur — paylaşılmış bağlantılar kırılmasın.
    /// </summary>
    private async Task<List<UserLocation>> ResolveLocationsAsync(
        List<string>? places,
        string? legacyCity,
        string? legacyDistrict,
        CancellationToken cancellationToken)
    {
        var stored = LocationCookie.Read(HttpContext);

        var raw = places is { Count: > 0 }
            ? places
            : string.IsNullOrWhiteSpace(legacyCity)
                ? []
                : [string.IsNullOrWhiteSpace(legacyDistrict) ? legacyCity : $"{legacyCity}|{legacyDistrict}"];

        // Adreste hiç konum yoksa kayıtlı konum uygulanır.
        if (raw.Count == 0)
        {
            var saved = await locations.ResolveAsync(User.UserId(), stored, cancellationToken);

            return saved.IsEmpty ? [] : [saved];
        }

        // Açık "tüm Türkiye": süzgeç yok, geçici seçim de "her yer"e çekilir.
        if (raw.Any(value => string.Equals(value, UserLocation.NationwideKey, StringComparison.OrdinalIgnoreCase)))
        {
            if (stored != UserLocation.Everywhere)
            {
                LocationCookie.Write(HttpContext, UserLocation.Everywhere);
            }

            return [];
        }

        var resolved = new List<UserLocation>();

        foreach (var value in raw)
        {
            if (UserLocation.Parse(value) is not { } parsed)
            {
                continue;
            }

            var normalized = await locations.NormalizeAsync(parsed.City, parsed.District, cancellationToken);

            // Tanınmayan il düşer; aynı konum iki kez seçilmiş olabilir.
            if (!normalized.IsEmpty && !resolved.Contains(normalized))
            {
                resolved.Add(normalized);
            }
        }

        // Tek konum seçiliyse geçici seçim de o olsun (nav ve ana sayfa onu okur).
        if (resolved.Count == 1 && stored != resolved[0])
        {
            LocationCookie.Write(HttpContext, resolved[0]);
        }

        return resolved;
    }

    private async Task<IReadOnlyList<CategoryOption>> LoadCategoriesAsync(CancellationToken cancellationToken)
    {
        // Sıra kardeşler arasında anlamlı: filtre sütunu dalları bu sırayla listeler.
        var categories = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new { c.Name, c.Slug })
            .ToListAsync(cancellationToken);

        // Derinlik slug yolundaki bölü sayısıyla belli — ağaç için ayrı sorgu gerekmiyor.
        return categories
            .Select(c => new CategoryOption(c.Name, c.Slug, c.Slug.Count(ch => ch == '/')))
            .ToList();
    }

    /// <summary>
    /// Kategori sütunu açılır liste değil, adım adım iniştir: seçim yokken kök dallar listelenir,
    /// bir dal seçilince üstteki iz + o dalın altları gelir. Yaprağa varınca liste biter ve
    /// yerini o kategorinin kendi filtrelerine (marka, model yılı, depolama …) bırakır.
    /// Her bağlantı kategoriye özel filtreleri düşürür — otomobilin markası telefonda anlam taşımaz.
    /// </summary>
    private static void BuildCategoryNavigation(SearchViewModel model)
    {
        // Ağaç slug yolundan okunur; ayrı bir üst-kimlik sorgusu gerekmiyor.
        static string? ParentOf(string slug)
        {
            var cut = slug.LastIndexOf('/');

            return cut < 0 ? null : slug[..cut];
        }

        string Url(string? slug) => UrlWithout(model, m =>
        {
            m.CategorySlug = slug;
            m.Category = CategoryFilters.Empty;
        });

        CategoryLink Link(CategoryOption option) => new(
            option.Name, option.Slug, Url(option.Slug),
            model.Categories.Any(c => ParentOf(c.Slug) == option.Slug));

        var current = model.Categories.FirstOrDefault(c => c.Slug == model.CategorySlug);

        if (current is not null)
        {
            var trail = new List<CategoryLink> { new("Tüm kategoriler", null, Url(null)) };
            var ancestors = new List<CategoryOption>();

            for (var slug = ParentOf(current.Slug); slug is not null; slug = ParentOf(slug))
            {
                if (model.Categories.FirstOrDefault(c => c.Slug == slug) is { } ancestor)
                {
                    // Aşağıdan yukarı yürünüyor; iz kökten okunsun diye başa eklenir.
                    ancestors.Insert(0, ancestor);
                }
            }

            trail.AddRange(ancestors.Select(Link));

            model.CategoryTrail = trail;
            model.CategoryCurrent = Link(current);
        }

        // Seçim yoksa (ya da slug tanınmıyorsa) kökler listelenir.
        model.CategoryChildren = model.Categories
            .Where(c => ParentOf(c.Slug) == current?.Slug)
            .Select(Link)
            .ToList();
    }

    /// <summary>Her çip, o filtre çıkarılmış hâlin adresini taşır.</summary>
    private static List<FilterChip> BuildChips(SearchViewModel model)
    {
        var chips = new List<FilterChip>();

        if (!string.IsNullOrWhiteSpace(model.CategorySlug))
        {
            var name = model.Categories.FirstOrDefault(c => c.Slug == model.CategorySlug)?.Name ?? model.CategorySlug;
            chips.Add(new FilterChip(name, UrlWithout(model, m => m.CategorySlug = null)));
        }

        foreach (var condition in model.Conditions)
        {
            chips.Add(new FilterChip(
                Turkish.Condition(condition),
                UrlWithout(model, m => m.Conditions = m.Conditions.Where(c => c != condition).ToList())));
        }

        if (model.MinPrice is not null || model.MaxPrice is not null)
        {
            var label = (model.MinPrice, model.MaxPrice) switch
            {
                ({ } lo, { } hi) => $"{Turkish.Money(lo)} – {Turkish.Money(hi)}",
                ({ } lo, null) => $"{Turkish.Money(lo)} üstü",
                (null, { } hi) => $"{Turkish.Money(hi)} altı",
                _ => ""
            };

            chips.Add(new FilterChip(label, UrlWithout(model, m => { m.MinPrice = null; m.MaxPrice = null; })));
        }

        // Konum çipi kaldırılınca "tüm Türkiye"ye düşer — adreste il olmaması kayıtlı
        // konumu geri getirirdi, çipin çarpısı ise açıkça ülke geneli demektir.
        // Her konum kendi çipini alır — üçünden birini kaldırmak diğer ikisini bozmasın.
        foreach (var location in model.Locations)
        {
            chips.Add(new FilterChip(location.ChipLabel, UrlWithout(model, m =>
            {
                m.Locations = m.Locations.Where(l => l != location).ToList();

                // Son konum da kaldırıldıysa seçim açıkça "tüm Türkiye" olur; yoksa
                // adreste konum kalmayınca kayıtlı konum geri gelirdi.
                m.Nationwide = m.Locations.Count == 0;

                // Ölçülecek tek bir merkez kalmadıysa mesafe süzgeci de düşer.
                if (m.Locations.Count != 1)
                {
                    m.DistanceKm = null;
                }
            })));
        }

        if (model.DistanceKm is { } km)
        {
            chips.Add(new FilterChip($"{km:0.#} km", UrlWithout(model, m => m.DistanceKm = null)));
        }

        if (model.MinSellerRating is { } rating)
        {
            chips.Add(new FilterChip($"{rating:0.#}+ puanlı satıcı", UrlWithout(model, m => m.MinSellerRating = null)));
        }

        if (model.IndividualOnly)
        {
            chips.Add(new FilterChip("Sadece bireysel", UrlWithout(model, m => m.IndividualOnly = false)));
        }

        if (model.RecentDays is { } recentDays)
        {
            var label = recentDays == 1 ? "Son 24 saat" : $"Son {recentDays} gün içinde";
            chips.Add(new FilterChip(label, UrlWithout(model, m => m.RecentDays = null)));
        }

        chips.AddRange(BuildCategoryChips(model));

        return chips;
    }

    /// <summary>Kategoriye özel filtrelerin çipleri — her biri kendini çıkaran adresi taşır.</summary>
    private static List<FilterChip> BuildCategoryChips(SearchViewModel model)
    {
        var filters = model.Category;
        var chips = new List<FilterChip>();

        foreach (var key in filters.Brands ?? [])
        {
            // Etiket için okunur marka adı; facet listesinde yoksa anahtarın kendisi yazılır.
            var name = model.Facets.Brands.FirstOrDefault(b => b.Key == key)?.Name ?? key;

            chips.Add(new FilterChip(name, UrlWithout(model, m => m.Category = m.Category with
            {
                Brands = m.Category.Brands!.Where(b => b != key).ToList(),
                Models = null,
                CarSeries = null,
                CarTrims = null
            })));
        }

        foreach (var carModel in filters.Models ?? [])
        {
            chips.Add(new FilterChip(carModel, UrlWithout(model, m => m.Category = m.Category with
            {
                Models = m.Category.Models!.Where(value => value != carModel).ToList()
                    is { Count: > 0 } remaining ? remaining : null,
                CarSeries = null,
                CarTrims = null
            })));
        }

        foreach (var series in filters.CarSeries ?? [])
        {
            chips.Add(new FilterChip(series, UrlWithout(model, m => m.Category = m.Category with
            {
                CarSeries = m.Category.CarSeries!.Where(value => value != series).ToList()
                    is { Count: > 0 } remaining ? remaining : null,
                CarTrims = null
            })));
        }

        foreach (var trim in filters.CarTrims ?? [])
        {
            chips.Add(new FilterChip(trim, UrlWithout(model, m => m.Category = m.Category with
            {
                CarTrims = m.Category.CarTrims!.Where(value => value != trim).ToList()
                    is { Count: > 0 } remaining ? remaining : null
            })));
        }

        foreach (var bodyType in filters.BodyTypes ?? [])
        {
            chips.Add(new FilterChip(bodyType, UrlWithout(model, m => m.Category = m.Category with
            {
                BodyTypes = m.Category.BodyTypes!.Where(value => value != bodyType).ToList()
            })));
        }

        foreach (var color in filters.Colors ?? [])
        {
            chips.Add(new FilterChip(color, UrlWithout(model, m => m.Category = m.Category with
            {
                Colors = m.Category.Colors!.Where(value => value != color).ToList()
            })));
        }

        foreach (var plateType in filters.PlateTypes ?? [])
        {
            var label = plateType == "tr" ? "TR Plaka" : "Yabancı Plaka";
            chips.Add(new FilterChip(label, UrlWithout(model, m => m.Category = m.Category with
            {
                PlateTypes = m.Category.PlateTypes!.Where(value => value != plateType).ToList()
            })));
        }

        foreach (var size in filters.StorageGb ?? [])
        {
            chips.Add(new FilterChip(Turkish.Storage(size), UrlWithout(model, m => m.Category = m.Category with
            {
                StorageGb = m.Category.StorageGb!.Where(s => s != size).ToList()
            })));
        }

        foreach (var size in filters.RamGb ?? [])
        {
            chips.Add(new FilterChip($"{size} GB RAM", UrlWithout(model, m => m.Category = m.Category with
            {
                RamGb = m.Category.RamGb!.Where(value => value != size).ToList()
            })));
        }

        foreach (var size in filters.ScreenInches ?? [])
        {
            chips.Add(new FilterChip($"{size:0.#}″ ekran", UrlWithout(model, m => m.Category = m.Category with
            {
                ScreenInches = m.Category.ScreenInches!.Where(value => value != size).ToList()
            })));
        }

        foreach (var key in filters.PartTypes ?? [])
        {
            var label = model.Facets.PartTypes.FirstOrDefault(option => option.Key == key)?.Label ?? key;
            chips.Add(new FilterChip(label, UrlWithout(model, m => m.Category = m.Category with
            {
                PartTypes = m.Category.PartTypes!.Where(value => value != key).ToList()
            })));
        }

        if (filters.ComputerWarranty is { } computerWarranty)
        {
            chips.Add(new FilterChip(
                computerWarranty ? "Garanti var" : "Garanti yok",
                UrlWithout(model, m => m.Category = m.Category with { ComputerWarranty = null })));
        }

        if (filters.MinBatteryPct is { } battery)
        {
            chips.Add(new FilterChip($"Batarya %{battery}+",
                UrlWithout(model, m => m.Category = m.Category with { MinBatteryPct = null })));
        }

        if (filters.Only5g)
        {
            chips.Add(new FilterChip("5G", UrlWithout(model, m => m.Category = m.Category with { Only5g = false })));
        }

        if (filters.MinYear is not null || filters.MaxYear is not null)
        {
            var label = (filters.MinYear, filters.MaxYear) switch
            {
                ({ } lo, { } hi) => $"{lo} – {hi}",
                ({ } lo, null) => $"{lo} ve sonrası",
                (null, { } hi) => $"{hi} ve öncesi",
                _ => ""
            };

            chips.Add(new FilterChip(label,
                UrlWithout(model, m => m.Category = m.Category with { MinYear = null, MaxYear = null })));
        }

        if (filters.MinKm is not null || filters.MaxKm is not null)
        {
            var label = (filters.MinKm, filters.MaxKm) switch
            {
                ({ } lo, { } hi) => $"{Turkish.Number(lo)} – {Turkish.Number(hi)} km",
                ({ } lo, null) => $"{Turkish.Number(lo)} km üstü",
                (null, { } hi) => $"{Turkish.Number(hi)} km altı",
                _ => ""
            };

            chips.Add(new FilterChip(label,
                UrlWithout(model, m => m.Category = m.Category with { MinKm = null, MaxKm = null })));
        }

        foreach (var fuel in filters.Fuels ?? [])
        {
            chips.Add(new FilterChip(fuel.ToString(), UrlWithout(model, m => m.Category = m.Category with
            {
                Fuels = m.Category.Fuels!.Where(f => f != fuel).ToList()
            })));
        }

        if (filters.PetrolLpg)
        {
            chips.Add(new FilterChip("Benzin & LPG",
                UrlWithout(model, m => m.Category = m.Category with { PetrolLpg = false })));
        }

        foreach (var transmission in filters.Transmissions ?? [])
        {
            chips.Add(new FilterChip(transmission.ToString(), UrlWithout(model, m => m.Category = m.Category with
            {
                Transmissions = m.Category.Transmissions!.Where(t => t != transmission).ToList()
            })));
        }

        if (filters.NoDamageRecord)
        {
            chips.Add(new FilterChip("Hasar kaydı yok",
                UrlWithout(model, m => m.Category = m.Category with { NoDamageRecord = false })));
        }

        if (filters.HeavyDamageRecord is { } heavyDamage)
        {
            chips.Add(new FilterChip(
                heavyDamage ? "Ağır hasar kayıtlı" : "Ağır hasar kaydı yok",
                UrlWithout(model, m => m.Category = m.Category with { HeavyDamageRecord = null })));
        }

        return chips;
    }

    private static string UrlWithout(SearchViewModel model, Action<SearchViewModel> remove)
    {
        var copy = new SearchViewModel
        {
            Text = model.Text,
            CategorySlug = model.CategorySlug,
            MinPrice = model.MinPrice,
            MaxPrice = model.MaxPrice,
            Conditions = [.. model.Conditions],
            Locations = [.. model.Locations],
            Nationwide = model.Nationwide,
            DistanceKm = model.DistanceKm,
            MinSellerRating = model.MinSellerRating,
            IndividualOnly = model.IndividualOnly,
            RecentDays = model.RecentDays,
            Sort = model.Sort,
            View = model.View,
            Categories = model.Categories,
            Category = model.Category,
            Facets = model.Facets
        };

        remove(copy);

        return SearchUrl.Build(copy);
    }
}
