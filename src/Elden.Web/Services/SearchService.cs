using System.Linq.Expressions;
using System.Globalization;
using System.Text;
using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NetTopologySuite.Geometries;

namespace Elden.Web.Services;

/// <summary>Arama (1b) ve filtre sütununun kategoriye özel seçenekleri.</summary>
public class SearchService(EldenDbContext db, ImageStorage storage, IMemoryCache? memoryCache = null)
{
    /// <summary>Bir sayfada en fazla kaç kart döner.</summary>
    private const int MaxPageSize = 96;

    /// <summary>
    /// Ulaşılabilecek en son sayfa. Derin sayfalama zaten anlamsız (bu kadar sonuç yok);
    /// sınır asıl olarak atlama sayısının taşmasını engellemek için var.
    /// </summary>
    private const int MaxPage = 10_000;
    private const string SearchVocabularyCacheKey = "search-vocabulary-v1";

    /// <summary>
    /// Bütün filtreler ekranın kendi modelinden gelir — model URL query'sinin birebir karşılığı,
    /// böylece sonuç paylaşılabilir ve geri tuşu çalışır.
    /// </summary>
    public async Task<SearchListingsResult> SearchAsync(
        SearchViewModel filter,
        double? latitude,
        double? longitude,
        int pageSize = 24,
        CancellationToken cancellationToken = default)
    {
        // Mesafe filtresi ve "bana en yakın" sıralaması için referans nokta.
        var origin = latitude is { } lat && longitude is { } lon ? Geo.CreatePoint(lon, lat) : null;

        var listings = db.Listings
            .AsNoTracking()
            .Where(l => l.Status == ListingStatus.Yayinda);

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var intent = await BuildSearchIntentAsync(filter.Text, cancellationToken);

            // Her kelime en az bir alanda bulunmalı. Böylece "Renault Clio otomatik"
            // Renault veya Clio yerine üç koşulu birden taşıyan ilanları döndürür.
            foreach (var term in intent.TextTerms)
            {
                var searched = term;
                listings = listings.Where(l =>
                    l.Title.Contains(searched)
                    || l.Description.Contains(searched)
                    || (l.Category != null && l.Category.Name.Contains(searched))
                    || (l.Car != null && (l.Car.Brand.Contains(searched)
                        || l.Car.Model.Contains(searched)
                        || (l.Car.Series != null && l.Car.Series.Contains(searched))
                        || (l.Car.Trim != null && l.Car.Trim.Contains(searched))
                        || l.Car.BodyType.Contains(searched)
                        || l.Car.Color.Contains(searched)))
                    || (l.Phone != null && (l.Phone.Brand.Contains(searched)
                        || l.Phone.Model.Contains(searched)
                        || l.Phone.Color.Contains(searched)))
                    || (l.Computer != null && (l.Computer.Brand.Contains(searched)
                        || (l.Computer.PartTypeLabel != null && l.Computer.PartTypeLabel.Contains(searched)))));
            }

            if (intent.Transmission is { } transmission)
            {
                listings = listings.Where(l => l.Car != null && l.Car.Transmission == transmission);
            }

            if (intent.Fuel is { } fuel)
            {
                listings = listings.Where(l => l.Car != null && l.Car.Fuel == fuel);
            }

            if (intent.RequiresLpg)
            {
                listings = listings.Where(l => l.Car != null && l.Car.HasLpg);
            }

            if (intent.ModelYear is { } modelYear)
            {
                listings = listings.Where(l => l.Car != null && l.Car.ModelYear == modelYear);
            }
        }

        listings = InCategory(listings, filter.CategorySlug);

        if (filter.Category is { IsEmpty: false } category)
        {
            listings = ApplyCategoryFilters(listings, category, FacetKindOf(filter.CategorySlug));
        }

        if (filter.MinPrice is { } min)
        {
            listings = listings.Where(l => l.Price >= min);
        }

        if (filter.MaxPrice is { } max)
        {
            listings = listings.Where(l => l.Price <= max);
        }

        if (filter.Conditions is { Count: > 0 } conditions)
        {
            listings = listings.Where(l => l.Condition != null && conditions.Contains(l.Condition.Value));
        }

        // İl/ilçe metni resmî yazımda saklanıyor (kayıt yolunda doğrulanır), bu yüzden
        // eşitlik güvenli. İlçe seçilmemişse il yeter — ilçesi boş arşiv ilanları da düşsün.
        listings = InLocations(listings, filter.Locations);

        if (origin is not null && filter.DistanceKm is { } km)
        {
            var metres = km * 1000;
            listings = listings.Where(l => l.Location != null && l.Location.Distance(origin) <= metres);
        }

        if (filter.MinSellerRating is { } rating)
        {
            listings = listings.Where(l => l.Import!.SellerRating >= rating);
        }

        if (filter.IndividualOnly)
        {
            // Kaynakta bireysel satıcı "regular"; kurumsal hesaplar ayrı tipte gelir.
            listings = listings.Where(l => l.Import == null || l.Import.SellerType == "regular");
        }

        if (filter.RecentDays is { } recentDays)
        {
            var earliest = DateTime.UtcNow.AddDays(-recentDays);
            listings = listings.Where(l => l.PublishedAt >= earliest);
        }

        var total = await listings.CountAsync(cancellationToken);

        // Satın alınmış öne çıkarma her sıralamada üste taşır — kullanıcı bunun için ödedi.
        // Fiyat ve mesafe sıralamalarında da geçerli: öne çıkanlar kendi aralarında o
        // ölçüte göre dizilir, ötekilerin üstünde kalır.
        var now = DateTime.UtcNow;
        var featuredFirst = listings.OrderByDescending(l => l.FeaturedUntil != null && l.FeaturedUntil > now);

        listings = filter.Sort switch
        {
            ListingSort.FiyatArtan => featuredFirst.ThenBy(l => l.Price).ThenByDescending(l => l.CreatedAt),
            ListingSort.FiyatAzalan => featuredFirst.ThenByDescending(l => l.Price).ThenByDescending(l => l.CreatedAt),
            ListingSort.EnYakin when origin is not null =>
                featuredFirst.ThenBy(l => l.Location == null ? double.MaxValue : l.Location.Distance(origin)),
            // Öne çıkarılan ilan tarihine göre; yoksa yayın tarihine.
            _ => featuredFirst.ThenByDescending(l => l.BumpedAt ?? l.CreatedAt)
        };

        // Sayfa numarası adres çubuğundan geliyor. Üst sınır olmazsa (sayfa-1)*boy çarpımı
        // int sınırını aşıyor, negatife dönüyor ve SQL Server "OFFSET negatif olamaz"
        // diyerek isteği reddediyor — /ara?sayfa=100000001 sunucu hatası veriyordu.
        var page = Math.Clamp(filter.Page, 1, MaxPage);
        var size = Math.Clamp(pageSize, 1, MaxPageSize);

        var rows = await listings
            .Skip((page - 1) * size)
            .Take(size)
            .Select(l => new
            {
                l.Id,
                l.Slug,
                l.Title,
                l.Price,
                l.City,
                l.District,
                l.Condition,
                l.CreatedAt,
                ImageCount = l.Import == null ? 0 : l.Import.ImageCount,
                Distance = origin == null || l.Location == null ? (double?)null : l.Location.Distance(origin) / 1000,
                IsFeatured = l.FeaturedUntil != null && l.FeaturedUntil > now,
                CoverKey = l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        // Adres üretimi depo uygulamasına ait; sorgu içinde çağrılamaz.
        var items = rows
            .Select(r => new ListingCardDto(
                r.Id, r.Slug, r.Title, r.Price, r.City, r.District, r.Condition, r.CreatedAt,
                r.ImageCount, r.Distance,
                r.CoverKey == null ? null : storage.GetUrl(r.CoverKey, ImageSize.Card),
                r.IsFeatured))
            .ToList();

        return new SearchListingsResult(items, total, page, size);
    }

    /// <summary>Üst çubukta yazarken gösterilecek kategori, marka/model ve ilan önerileri.</summary>
    public async Task<IReadOnlyList<SearchSuggestionDto>> GetSuggestionsAsync(
        string? text,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        var query = text?.Trim();

        if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
        {
            return [];
        }

        query = query[..Math.Min(query.Length, 80)];
        var vocabulary = await GetSearchVocabularyAsync(cancellationToken);
        var scoredTerms = vocabulary.Terms
            .Select(term => new { Term = term, Score = SuggestionScore(query, term.Label) })
            .Where(result => result.Score < int.MaxValue)
            .OrderBy(result => result.Score)
            .ThenBy(result => result.Term.Label.Length)
            .Take(Math.Max(4, limit - 2))
            .Select(result => new SearchSuggestionDto(
                result.Term.Label,
                result.Term.Detail,
                result.Term.Url,
                result.Term.Kind))
            .ToList();

        // Doğrudan eşleşen birkaç ilan da listelenir; geniş katalog taraması bellekte,
        // ilan başlıkları ise SQL'de sınırlı bir sorguyla alınır.
        var listingRows = await db.Listings
            .AsNoTracking()
            .Where(listing => listing.Status == ListingStatus.Yayinda
                              && listing.Title.Contains(query))
            .OrderByDescending(listing => listing.FeaturedUntil)
            .ThenByDescending(listing => listing.CreatedAt)
            .Take(3)
            .Select(listing => new
            {
                listing.Id,
                listing.Slug,
                listing.Title,
                listing.Price,
                listing.City
            })
            .ToListAsync(cancellationToken);

        var culture = CultureInfo.GetCultureInfo("tr-TR");
        var listingSuggestions = listingRows.Select(listing => new SearchSuggestionDto(
            listing.Title,
            $"{listing.Price.ToString("N0", culture)} TL · {listing.City}",
            $"/ilan/{listing.Slug}-{listing.Id}",
            "listing"));

        return scoredTerms
            .Concat(listingSuggestions)
            .GroupBy(suggestion => suggestion.Url, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Take(Math.Clamp(limit, 1, 12))
            .ToList();
    }

    private async Task<SearchIntent> BuildSearchIntentAsync(
        string text,
        CancellationToken cancellationToken)
    {
        var vocabulary = await GetSearchVocabularyAsync(cancellationToken);
        var words = new List<string>();
        TransmissionType? transmission = null;
        FuelType? fuel = null;
        var requiresLpg = false;
        int? modelYear = null;

        foreach (var raw in SearchText.Tokens(text))
        {
            var normalized = SearchText.Normalize(raw);

            switch (normalized)
            {
                case "otomatik":
                    transmission = TransmissionType.Otomatik;
                    continue;
                case "manuel":
                case "manual":
                    transmission = TransmissionType.Manuel;
                    continue;
                case "benzin":
                case "benzinli":
                    fuel = FuelType.Benzin;
                    continue;
                case "dizel":
                    fuel = FuelType.Dizel;
                    continue;
                case "elektrik":
                case "elektrikli":
                    fuel = FuelType.Elektrik;
                    continue;
                case "hibrit":
                case "hybrid":
                    fuel = FuelType.Hibrit;
                    continue;
                case "lpg":
                case "lpgli":
                    requiresLpg = true;
                    continue;
            }

            if (raw.Length == 4
                && int.TryParse(raw, out var year)
                && year is >= 1950 and <= 2100)
            {
                modelYear = year;
                continue;
            }

            words.Add(SearchText.CorrectToken(raw, vocabulary.Words));
        }

        return new SearchIntent(words, transmission, fuel, requiresLpg, modelYear);
    }

    private async Task<SearchVocabulary> GetSearchVocabularyAsync(CancellationToken cancellationToken)
    {
        if (memoryCache?.TryGetValue(SearchVocabularyCacheKey, out SearchVocabulary? cached) == true
            && cached is not null)
        {
            return cached;
        }

        var categories = await db.Categories.AsNoTracking()
            .Where(category => category.IsActive)
            .Select(category => new { category.Name, category.Slug })
            .ToListAsync(cancellationToken);

        var cars = await db.CarDetails.AsNoTracking()
            .Where(car => car.Listing!.Status == ListingStatus.Yayinda)
            .Select(car => new { car.Brand, car.Series, car.Model, car.Trim })
            .Distinct()
            .ToListAsync(cancellationToken);

        var phones = await db.PhoneDetails.AsNoTracking()
            .Where(phone => phone.Listing!.Status == ListingStatus.Yayinda)
            .Select(phone => new { phone.Brand, phone.Model })
            .Distinct()
            .ToListAsync(cancellationToken);

        var computers = await db.ComputerDetails.AsNoTracking()
            .Where(computer => computer.Listing!.Status == ListingStatus.Yayinda)
            .Select(computer => new { computer.Brand, computer.PartTypeLabel })
            .Distinct()
            .ToListAsync(cancellationToken);

        var terms = new List<SearchTerm>();

        foreach (var category in categories)
        {
            terms.Add(new SearchTerm(
                category.Name,
                "Kategori",
                $"/ara?kategori={Uri.EscapeDataString(category.Slug)}",
                "category"));
        }

        AddTerms(terms, cars.Select(car => car.Brand), "Otomobil markası", "brand");
        AddTerms(terms, cars.Select(car => car.Series), "Otomobil modeli", "model");
        AddTerms(terms, cars.Select(car => car.Model), "Otomobil modeli", "model");

        // Arşiv CSV'sindeki Trim alanı "CLIO HB JOY 1.0 TCE" gibi birleşik bir metin.
        // Öneride bunu göstermek yerine ilan formunun temiz marka/model/donanım kataloğu kullanılır.
        var carCatalog = DraftService.SharedCarCatalog;
        AddTerms(terms, carCatalog.Brands, "Otomobil markası", "brand");
        AddTerms(terms, carCatalog.SeriesByBrand.Values.SelectMany(values => values), "Otomobil modeli", "model");
        AddTerms(terms,
            carCatalog.ModelsByBrandAndSeries.Values
                .SelectMany(bySeries => bySeries.Values)
                .SelectMany(values => values),
            "Otomobil seri/motor seçeneği",
            "model");
        AddTerms(terms,
            carCatalog.TrimsByBrandSeriesAndModel.Values
                .SelectMany(bySeries => bySeries.Values)
                .SelectMany(byModel => byModel.Values)
                .SelectMany(values => values),
            "Otomobil donanımı",
            "trim");
        AddTerms(terms, phones.Select(phone => phone.Brand), "Telefon markası", "brand");
        AddTerms(terms, phones.Select(phone => phone.Model), "Telefon modeli", "model");
        AddTerms(terms, computers.Select(computer => computer.Brand), "Bilgisayar markası", "brand");
        AddTerms(terms, computers.Select(computer => computer.PartTypeLabel), "Bilgisayar bileşeni", "category");

        terms = terms
            .Where(term => !string.IsNullOrWhiteSpace(term.Label))
            .GroupBy(term => $"{term.Kind}:{SearchText.Normalize(term.Label)}")
            .Select(group => group.First())
            .ToList();

        var words = terms
            .SelectMany(term => SearchText.Tokens(term.Label))
            .Where(word => SearchText.Normalize(word).Length >= 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var vocabulary = new SearchVocabulary(terms, words);
        memoryCache?.Set(SearchVocabularyCacheKey, vocabulary, TimeSpan.FromMinutes(15));
        return vocabulary;
    }

    private static void AddTerms(
        ICollection<SearchTerm> target,
        IEnumerable<string?> values,
        string detail,
        string kind)
    {
        foreach (var value in values.Where(value => !string.IsNullOrWhiteSpace(value)).Cast<string>())
        {
            target.Add(new SearchTerm(
                value,
                detail,
                $"/ara?q={Uri.EscapeDataString(value)}",
                kind));
        }
    }

    private static int SuggestionScore(string query, string candidate)
    {
        var normalizedQuery = SearchText.Normalize(query);
        var normalizedCandidate = SearchText.Normalize(candidate);

        if (normalizedCandidate.StartsWith(normalizedQuery, StringComparison.Ordinal))
        {
            return 0;
        }

        var containsAt = normalizedCandidate.IndexOf(normalizedQuery, StringComparison.Ordinal);

        if (containsAt >= 0)
        {
            return 5 + containsAt;
        }

        var lastToken = SearchText.Tokens(query).LastOrDefault();

        if (lastToken is null)
        {
            return int.MaxValue;
        }

        var normalizedLastToken = SearchText.Normalize(lastToken);
        var allowed = normalizedLastToken.Length >= 6 ? 2 : 1;
        var distances = SearchText.Tokens(candidate)
            .Append(candidate)
            .Select(part => new { Part = part, Normalized = SearchText.Normalize(part) })
            .Where(part => Math.Abs(part.Normalized.Length - normalizedLastToken.Length) <= allowed)
            .Select(part => SearchText.Distance(normalizedLastToken, part.Normalized))
            .ToList();
        var distance = distances.Count == 0 ? int.MaxValue : distances.Min();
        return distance <= allowed ? 20 + distance : int.MaxValue;
    }

    private sealed record SearchIntent(
        IReadOnlyList<string> TextTerms,
        TransmissionType? Transmission,
        FuelType? Fuel,
        bool RequiresLpg,
        int? ModelYear);

    private sealed record SearchVocabulary(
        IReadOnlyList<SearchTerm> Terms,
        IReadOnlyCollection<string> Words);

    private sealed record SearchTerm(string Label, string Detail, string Url, string Kind);

    /// <summary>Seçili kategorinin ek filtre seçenekleri. Modellenmemiş dallarda boş döner.</summary>
    public async Task<SearchFacets> GetFacetsAsync(
        string? categorySlug,
        IReadOnlyList<string>? selectedBrands = null,
        IReadOnlyList<string>? selectedModels = null,
        IReadOnlyList<string>? selectedCarSeries = null,
        CancellationToken cancellationToken = default)
    {
        var kind = FacetKindOf(categorySlug);

        if (kind == SearchFacetKind.None)
        {
            return SearchFacets.Empty;
        }

        var listings = InCategory(
            db.Listings.AsNoTracking().Where(l => l.Status == ListingStatus.Yayinda),
            categorySlug);

        return kind switch
        {
            SearchFacetKind.Phone => await PhoneFacetsAsync(listings, selectedBrands, cancellationToken),
            SearchFacetKind.Car => await CarFacetsAsync(
                listings, selectedBrands, selectedModels, selectedCarSeries, cancellationToken),
            SearchFacetKind.Computer => await ComputerFacetsAsync(listings, cancellationToken),
            _ => SearchFacets.Empty
        };
    }

    /// <summary>
    /// Seçili yol hangi tiplenmiş detay tablosunu işaret ediyor? Elektronik artık hem telefon
    /// hem bilgisayar içerdiği için kök dal tek başına telefon filtresi göstermez.
    /// </summary>
    public static SearchFacetKind FacetKindOf(string? categorySlug)
    {
        var slug = categorySlug?.Trim();

        if (slug == CategorySlugs.Vehicles
            || slug == CategorySlugs.Cars
            || slug?.StartsWith(CategorySlugs.Cars + "/", StringComparison.Ordinal) == true)
        {
            return SearchFacetKind.Car;
        }

        if (slug == CategorySlugs.Computers
            || slug?.StartsWith(CategorySlugs.Computers + "/", StringComparison.Ordinal) == true)
        {
            return SearchFacetKind.Computer;
        }

        return slug == CategorySlugs.Phones
               || slug?.StartsWith(CategorySlugs.Phones + "/", StringComparison.Ordinal) == true
            ? SearchFacetKind.Phone
            : SearchFacetKind.None;
    }

    /// <summary>
    /// Slug bir yol: "elektronik/telefon" alt dallarını da kapsar.
    /// Arama ve filtre seçenekleri aynı kuralı kullanmalı, bu yüzden tek yerde durur.
    /// </summary>
    public static IQueryable<Listing> InCategory(IQueryable<Listing> listings, string? categorySlug)
    {
        if (string.IsNullOrWhiteSpace(categorySlug))
        {
            return listings;
        }

        var slug = categorySlug.Trim();

        return listings.Where(l => l.Category!.Slug == slug || l.Category.Slug.StartsWith(slug + "/"));
    }

    /// <summary>
    /// Kategoriye özel süzgeçler. Marka her iki detay tablosunda da aranır: kategori
    /// seçilmemişken "APPLE" ile telefon, "BMW" ile otomobil sonucu gelir.
    /// </summary>
    /// <summary>
    /// Seçili konumların herhangi birine düşen ilanlar. Her konum ya bir il (ilin tamamı)
    /// ya da bir il+ilçe çiftidir; koşullar VEYA ile birleşir.
    ///
    /// Çift, tek bir ifadede <c>City == x AND District == y</c> olarak kurulur — il ve ilçe
    /// ayrı listelerle süzülseydi çapraz eşleşme olurdu: "İstanbul|Kadıköy" ve "İzmir|Merkez"
    /// seçimi "İzmir|Kadıköy"ü de yakalardı. Değerler sabit değil, parametre olarak geçer
    /// (kapanış üzerinden okunur) — her şehir için ayrı sorgu planı üretilmesin.
    /// </summary>
    private static IQueryable<Listing> InLocations(
        IQueryable<Listing> listings, IReadOnlyList<UserLocation> locations)
    {
        var usable = locations.Where(l => !l.IsEmpty).ToList();

        if (usable.Count == 0)
        {
            return listings;
        }

        var parameter = Expression.Parameter(typeof(Listing), "l");
        Expression? any = null;

        foreach (var location in usable)
        {
            Expression clause = Expression.Equal(
                Expression.Property(parameter, nameof(Listing.City)),
                Parameterized(location.City));

            if (location.HasDistrict)
            {
                clause = Expression.AndAlso(clause, Expression.Equal(
                    Expression.Property(parameter, nameof(Listing.District)),
                    Parameterized(location.District)));
            }

            any = any is null ? clause : Expression.OrElse(any, clause);
        }

        return listings.Where(Expression.Lambda<Func<Listing, bool>>(any!, parameter));
    }

    /// <summary>
    /// Değeri sabit olarak değil, bir nesnenin alanı olarak sarar. EF bunu kapanış değişkeni
    /// sayıp SQL parametresi üretir; <c>Expression.Constant</c> olsaydı değer sorguya gömülürdü.
    /// </summary>
    private static Expression Parameterized(string? value) =>
        Expression.Field(Expression.Constant(new Holder(value)), nameof(Holder.Value));

    private sealed class Holder(string? value)
    {
        public readonly string? Value = value;
    }

    private static IQueryable<Listing> ApplyCategoryFilters(
        IQueryable<Listing> listings,
        CategoryFilters filters,
        SearchFacetKind facetKind)
    {
        if (filters.Brands is { Count: > 0 } brands)
        {
            listings = facetKind switch
            {
                SearchFacetKind.Phone => listings.Where(l =>
                    l.Phone != null && brands.Contains(l.Phone.BrandKey)),
                SearchFacetKind.Car => listings.Where(l =>
                    l.Car != null && brands.Contains(l.Car.BrandKey)),
                SearchFacetKind.Computer => listings.Where(l =>
                    l.Computer != null && brands.Contains(l.Computer.BrandKey)),
                _ => listings.Where(l =>
                    (l.Phone != null && brands.Contains(l.Phone.BrandKey))
                    || (l.Car != null && brands.Contains(l.Car.BrandKey))
                    || (l.Computer != null && brands.Contains(l.Computer.BrandKey)))
            };
        }

        if (filters.Models is { Count: > 0 } models)
        {
            listings = facetKind == SearchFacetKind.Car
                ? listings.Where(l => l.Car != null
                    && ((l.Car.Series != null && l.Car.Series != "" && models.Contains(l.Car.Series))
                        || ((l.Car.Series == null || l.Car.Series == "") && models.Contains(l.Car.Model))))
                : listings.Where(l => l.Phone != null && models.Contains(l.Phone.Model));
        }

        if (filters.CarSeries is { Count: > 0 } carSeries)
        {
            listings = InCarCatalogValues(listings, carSeries, engineLevel: true);
        }

        if (filters.CarTrims is { Count: > 0 } carTrims)
        {
            listings = InCarCatalogValues(listings, carTrims, engineLevel: false);
        }

        if (filters.BodyTypes is { Count: > 0 } bodyTypes)
        {
            listings = listings.Where(l => l.Car != null && bodyTypes.Contains(l.Car.BodyType));
        }

        if (filters.Colors is { Count: > 0 } colors)
        {
            listings = listings.Where(l =>
                (l.Car != null && colors.Contains(l.Car.Color))
                || (l.Phone != null && colors.Contains(l.Phone.Color)));
        }

        if (filters.PlateTypes is { Count: > 0 } plateTypes)
        {
            var includeTr = plateTypes.Contains("tr");
            var includeForeign = plateTypes.Contains("yabanci");

            if (includeTr && !includeForeign)
            {
                listings = listings.Where(l => l.Car != null && l.Car.Plate == PlateType.TrPlaka);
            }
            else if (includeForeign && !includeTr)
            {
                // MA plaka da TR plaka dışındaki yabancı plaka grubundadır.
                listings = listings.Where(l => l.Car != null && l.Car.Plate != PlateType.TrPlaka);
            }
        }

        if (filters.StorageGb is { Count: > 0 } storage)
        {
            listings = listings.Where(l => l.Phone != null && l.Phone.StorageGb != null
                                           && storage.Contains(l.Phone.StorageGb.Value));
        }

        if (filters.RamGb is { Count: > 0 } ram)
        {
            listings = listings.Where(l => l.Computer != null && l.Computer.RamGb != null
                                           && ram.Contains(l.Computer.RamGb.Value));
        }

        if (filters.ScreenInches is { Count: > 0 } screens)
        {
            listings = listings.Where(l => l.Computer != null && l.Computer.ScreenInches != null
                                           && screens.Contains(l.Computer.ScreenInches.Value));
        }

        if (filters.PartTypes is { Count: > 0 } partTypes)
        {
            listings = listings.Where(l => l.Computer != null && l.Computer.PartType != null
                                           && partTypes.Contains(l.Computer.PartType));
        }

        if (filters.ComputerWarranty is { } computerWarranty)
        {
            listings = listings.Where(l => l.Computer != null
                                           && l.Computer.HasWarranty == computerWarranty);
        }

        if (filters.MinBatteryPct is { } battery)
        {
            listings = listings.Where(l => l.Phone != null && l.Phone.BatteryPctLow >= battery);
        }

        if (filters.Only5g)
        {
            listings = listings.Where(l => l.Phone != null && l.Phone.Has5g == true);
        }

        if (filters.MinYear is { } minYear)
        {
            listings = listings.Where(l => l.Car != null && l.Car.ModelYear >= minYear);
        }

        if (filters.MaxYear is { } maxYear)
        {
            listings = listings.Where(l => l.Car != null && l.Car.ModelYear <= maxYear);
        }

        if (filters.MinKm is { } minKm)
        {
            listings = listings.Where(l => l.Car != null && l.Car.Km >= minKm);
        }

        if (filters.MaxKm is { } maxKm)
        {
            listings = listings.Where(l => l.Car != null && l.Car.Km <= maxKm);
        }

        if (filters.Fuels is { Count: > 0 } fuels && filters.PetrolLpg)
        {
            listings = listings.Where(l => l.Car != null
                && (fuels.Contains(l.Car.Fuel)
                    || (l.Car.Fuel == FuelType.Benzin && l.Car.HasLpg)));
        }
        else if (filters.Fuels is { Count: > 0 } selectedFuels)
        {
            listings = listings.Where(l => l.Car != null && selectedFuels.Contains(l.Car.Fuel));
        }
        else if (filters.PetrolLpg)
        {
            listings = listings.Where(l => l.Car != null
                && l.Car.Fuel == FuelType.Benzin && l.Car.HasLpg);
        }

        if (filters.Transmissions is { Count: > 0 } transmissions)
        {
            listings = listings.Where(l => l.Car != null && transmissions.Contains(l.Car.Transmission));
        }

        if (filters.NoDamageRecord)
        {
            listings = listings.Where(l => l.Car != null && !l.Car.HasDamageRecord);
        }

        if (filters.HeavyDamageRecord is { } heavyDamage)
        {
            listings = listings.Where(l => l.Car != null && l.Car.HasHeavyDamageRecord == heavyDamage);
        }

        return listings;
    }

    private static async Task<SearchFacets> PhoneFacetsAsync(
        IQueryable<Listing> listings,
        IReadOnlyList<string>? selectedBrands,
        CancellationToken cancellationToken)
    {
        var brands = await listings
            .Where(l => l.Phone != null && l.Phone.BrandKey != "")
            .GroupBy(l => new { l.Phone!.BrandKey, l.Phone.Brand })
            .Select(g => new { g.Key.BrandKey, g.Key.Brand, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Model listesi ancak marka seçiliyken anlamlı: "iPhone 13" ile "Galaxy A54" aynı
        // listede yan yana duramaz, üstelik marka seçilmeden liste yüzlerce satır olurdu.
        // Otomobildeki davranışın aynısı (bkz. CarFacetsAsync).
        var models = new List<ModelFacet>();

        if (selectedBrands is { Count: > 0 })
        {
            var selectedBrandKeys = selectedBrands.ToList();

            var modelRows = await listings
                .Where(l => l.Phone != null
                    && selectedBrandKeys.Contains(l.Phone.BrandKey)
                    && l.Phone.Model != "")
                .GroupBy(l => l.Phone!.Model)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            models = OrderModels(modelRows.Select(row => (row.Name, row.Count)));
        }

        var storage = await listings
            .Where(l => l.Phone != null && l.Phone.StorageGb != null)
            .Select(l => l.Phone!.StorageGb!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        var colorRows = await listings
            .Where(l => l.Phone != null && l.Phone.Color != "")
            .GroupBy(l => l.Phone!.Color)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var colors = colorRows
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Name)
            .Select(row => new ColorFacet(row.Name, row.Count))
            .ToList();

        return new SearchFacets(
            SearchFacetKind.Phone,
            MergeBrands(brands.Select(b => (b.BrandKey, b.Brand, b.Count))),
            models,
            [],
            colors,
            [.. storage.Order()],
            null,
            null,
            [],
            [],
            [],
            [],
            []);
    }

    /// <summary>
    /// Bilgisayar markası, RAM ve ekran boyutu seçenekleri seçili kategori dalındaki gerçek
    /// ilanlardan üretilir; masaüstü ile dizüstü birbirinin değerlerini kirletmez.
    /// </summary>
    private static async Task<SearchFacets> ComputerFacetsAsync(
        IQueryable<Listing> listings,
        CancellationToken cancellationToken)
    {
        var brands = await listings
            .Where(l => l.Computer != null && l.Computer.BrandKey != "")
            .GroupBy(l => new { l.Computer!.BrandKey, l.Computer.Brand })
            .Select(g => new { g.Key.BrandKey, g.Key.Brand, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var ram = await listings
            .Where(l => l.Computer != null && l.Computer.RamGb != null && l.Computer.RamGb > 0)
            .Select(l => l.Computer!.RamGb!.Value)
            .Distinct()
            .OrderBy(value => value)
            .ToListAsync(cancellationToken);

        var screens = await listings
            .Where(l => l.Computer != null
                        && l.Computer.ScreenInches != null
                        && l.Computer.ScreenInches > 0)
            .Select(l => l.Computer!.ScreenInches!.Value)
            .Distinct()
            .OrderBy(value => value)
            .ToListAsync(cancellationToken);

        var partTypeRows = await listings
            .Where(l => l.Computer != null && l.Computer.PartType != null && l.Computer.PartType != "")
            .GroupBy(l => new { l.Computer!.PartType, l.Computer.PartTypeLabel })
            .Select(group => new
            {
                Key = group.Key.PartType!,
                Label = group.Key.PartTypeLabel,
                Count = group.Count()
            })
            .ToListAsync(cancellationToken);

        var partTypes = partTypeRows
            .GroupBy(row => row.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new PartTypeFacet(
                group.Key,
                group.OrderByDescending(row => row.Count)
                    .Select(row => row.Label)
                    .FirstOrDefault(label => !string.IsNullOrWhiteSpace(label)) ?? group.Key,
                group.Sum(row => row.Count)))
            .OrderByDescending(option => option.Count)
            .ThenBy(option => option.Label)
            .ToList();

        return new SearchFacets(
            SearchFacetKind.Computer,
            MergeBrands(brands.Select(b => (b.BrandKey, b.Brand, b.Count))),
            [],
            [],
            [],
            [],
            null,
            null,
            ram,
            screens,
            partTypes,
            [],
            []);
    }

    /// <summary>
    /// Model listesi: çok ilanı olan üstte, eşitlikte ada göre. Otomobil ve telefon aynı
    /// biçimi kullanıyor — sorgu ayrı (detay tabloları ayrı), sıralama ortak.
    /// </summary>
    private static List<ModelFacet> OrderModels(IEnumerable<(string Name, int Count)> rows) =>
        [.. rows
            .GroupBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => (
                Name: group.OrderByDescending(row => row.Count).First().Name,
                Count: group.Sum(row => row.Count)))
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Name)
            .Select(row => new ModelFacet(row.Name, row.Count))];

    private static async Task<SearchFacets> CarFacetsAsync(
        IQueryable<Listing> listings,
        IReadOnlyList<string>? selectedBrands,
        IReadOnlyList<string>? selectedModels,
        IReadOnlyList<string>? selectedCarSeries,
        CancellationToken cancellationToken)
    {
        var brands = await listings
            .Where(l => l.Car != null && l.Car.BrandKey != "")
            .GroupBy(l => new { l.Car!.BrandKey, l.Car.Brand })
            .Select(g => new { g.Key.BrandKey, g.Key.Brand, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var years = await listings
            .Where(l => l.Car != null && l.Car.ModelYear > 0)
            .Select(l => (int?)l.Car!.ModelYear)
            .ToListAsync(cancellationToken);

        var bodyTypeRows = await listings
            .Where(l => l.Car != null && l.Car.BodyType != "")
            .GroupBy(l => l.Car!.BodyType)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var bodyTypes = bodyTypeRows
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Name)
            .Select(row => new BodyTypeFacet(row.Name, row.Count))
            .ToList();

        var colorRows = await listings
            .Where(l => l.Car != null && l.Car.Color != "")
            .GroupBy(l => l.Car!.Color)
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var colors = colorRows
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Name)
            .Select(row => new ColorFacet(row.Name, row.Count))
            .ToList();

        var mergedBrands = MergeBrands(brands.Select(b => (b.BrandKey, b.Brand, b.Count)));
        var models = new List<ModelFacet>();
        var series = new List<ModelFacet>();
        var trims = new List<ModelFacet>();

        if (selectedBrands is { Count: > 0 })
        {
            // EF Core, record DTO'ya projeksiyondan sonra OrderBy uygulanan ifadeyi SQL'e
            // çeviremiyor. Gruplama ve sayım SQL'de, görünüm modeline dönüşüm/sıralama bellekte.
            var selectedBrandKeys = selectedBrands.ToList();
            var modelRows = await listings
                .Where(l => l.Car != null
                    && selectedBrandKeys.Contains(l.Car.BrandKey)
                    && ((l.Car.Series != null && l.Car.Series != "") || l.Car.Model != ""))
                // Yeni ilanlarda ürün ailesi Series alanındadır (Clio); arşiv
                // aktarımında aynı değer Model alanında bulunur. Kullanıcıya tek liste gösterilir.
                .GroupBy(l => l.Car!.Series != null && l.Car.Series != ""
                    ? l.Car.Series
                    : l.Car.Model)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);

            models = OrderModels(modelRows.Select(row => (row.Name, row.Count)));
        }

        // Alt seviyeler yalnızca tek bir üst seçim varken açılır. Böylece örneğin Renault
        // Clio motorları ile Fiat Egea motorları aynı listede birbirine karışmaz.
        if (selectedBrands is { Count: 1 }
            && selectedModels is { Count: 1 }
            && mergedBrands.FirstOrDefault(brand => brand.Key == selectedBrands[0]) is { } selectedBrand)
        {
            var modelLine = selectedModels[0];
            var selectedBrandKey = selectedBrands[0];
            var rows = await listings
                .Where(l => l.Car != null
                    && l.Car.BrandKey == selectedBrandKey
                    && ((l.Car.Series != null && l.Car.Series == modelLine)
                        || ((l.Car.Series == null || l.Car.Series == "") && l.Car.Model == modelLine)))
                .Select(l => new CarFacetRow(l.Car!.Series, l.Car.Model, l.Car.Trim))
                .ToListAsync(cancellationToken);

            var catalog = DraftService.SharedCarCatalog;
            series = OrderModels(catalog.ModelsFor(selectedBrand.Name, modelLine)
                .Select(value => (value, rows.Count(row => MatchesCarSeries(row, value))))
                .Where(option => option.Item2 > 0));

            if (selectedCarSeries is { Count: 1 })
            {
                var engine = selectedCarSeries[0];
                trims = OrderModels(catalog.TrimsFor(selectedBrand.Name, modelLine, engine)
                    .Select(value => (value, rows.Count(row =>
                        MatchesCarSeries(row, engine) && MatchesCarTrim(row, value))))
                    .Where(option => option.Item2 > 0));
            }
        }

        return new SearchFacets(
            SearchFacetKind.Car,
            mergedBrands,
            models,
            bodyTypes,
            colors,
            [],
            years.Count > 0 ? years.Min() : null,
            years.Count > 0 ? years.Max() : null,
            [],
            [],
            [],
            series,
            trims);
    }

    private sealed record CarFacetRow(string? Series, string Model, string? Trim);

    private static bool MatchesCarSeries(CarFacetRow row, string value) =>
        !string.IsNullOrWhiteSpace(row.Series)
            ? string.Equals(row.Model, value, StringComparison.OrdinalIgnoreCase)
            : ContainsCarValue(row.Trim, value);

    private static bool MatchesCarTrim(CarFacetRow row, string value) =>
        !string.IsNullOrWhiteSpace(row.Series)
            ? string.Equals(row.Trim, value, StringComparison.OrdinalIgnoreCase)
            : ContainsCarValue(row.Trim, value);

    private static bool ContainsCarValue(string? source, string value)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return NormalizeCarValue(source).Contains(NormalizeCarValue(value), StringComparison.Ordinal);
    }

    private static string NormalizeCarValue(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value.ToUpper(CultureInfo.GetCultureInfo("tr-TR")).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark
                && char.IsLetterOrDigit(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Yeni ilanların ayrık alanları ile arşiv ilanlarının birleşik paket metnini aynı
    /// filtrede buluşturur. Dinamik ifade SQL'e çevrildiği için süzme belleğe taşınmaz.
    /// </summary>
    private static IQueryable<Listing> InCarCatalogValues(
        IQueryable<Listing> listings,
        IReadOnlyList<string> values,
        bool engineLevel)
    {
        var listing = Expression.Parameter(typeof(Listing), "l");
        var car = Expression.Property(listing, nameof(Listing.Car));
        var carExists = Expression.NotEqual(car, Expression.Constant(null, typeof(CarDetail)));
        var series = Expression.Property(car, nameof(CarDetail.Series));
        var model = Expression.Property(car, nameof(CarDetail.Model));
        var trim = Expression.Property(car, nameof(CarDetail.Trim));
        var empty = Expression.Constant(string.Empty);
        var hasSeries = Expression.AndAlso(
            Expression.NotEqual(series, Expression.Constant(null, typeof(string))),
            Expression.NotEqual(series, empty));
        var noSeries = Expression.Not(hasSeries);
        Expression? selected = null;

        foreach (var value in values.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct())
        {
            var constant = Expression.Constant(value);
            var compact = Expression.Constant(CompactCarSqlValue(value));
            Expression clause;

            if (engineLevel)
            {
                var normalized = Expression.AndAlso(hasSeries, Expression.Equal(model, constant));
                var legacy = Expression.AndAlso(noSeries, ContainsExpression(trim, compact));
                clause = Expression.OrElse(normalized, legacy);
            }
            else
            {
                var normalized = Expression.AndAlso(hasSeries, Expression.Equal(trim, constant));
                var legacy = Expression.AndAlso(noSeries, ContainsExpression(trim, compact));
                clause = Expression.OrElse(normalized, legacy);
            }

            selected = selected is null ? clause : Expression.OrElse(selected, clause);
        }

        if (selected is null)
        {
            return listings;
        }

        return listings.Where(Expression.Lambda<Func<Listing, bool>>(
            Expression.AndAlso(carExists, selected), listing));
    }

    private static string CompactCarSqlValue(string value) =>
        string.Concat(value.Where(char.IsLetterOrDigit));

    private static Expression ContainsExpression(Expression source, Expression value)
    {
        var compactSource = source;

        foreach (var removable in new[] { " ", ".", "-", "/", "_" })
        {
            compactSource = Expression.Call(
                compactSource,
                nameof(string.Replace),
                Type.EmptyTypes,
                Expression.Constant(removable),
                Expression.Constant(string.Empty));
        }

        return Expression.AndAlso(
            Expression.NotEqual(source, Expression.Constant(null, typeof(string))),
            Expression.Call(compactSource, nameof(string.Contains), Type.EmptyTypes, value));
    }

    /// <summary>
    /// Aynı anahtarın farklı yazımları ("Apple", "APPLE") tek satırda toplanır; en çok
    /// ilanı olan marka üstte, eşitlikte Türkçe alfabetik.
    /// </summary>
    private static List<BrandFacet> MergeBrands(IEnumerable<(string Key, string Name, int Count)> rows)
    {
        var comparer = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: false);

        return rows
            .GroupBy(r => r.Key)
            .Select(g => new BrandFacet(g.Key, g.OrderByDescending(r => r.Count).First().Name, g.Sum(r => r.Count)))
            .OrderByDescending(b => b.Count)
            .ThenBy(b => b.Name, comparer)
            .ToList();
    }
}
