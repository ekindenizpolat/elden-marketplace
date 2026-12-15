using System.Globalization;
using System.Text;
using System.Text.Json;
using Elden.Web.Data;
using Elden.Web.Formatting;
using Elden.Web.Models;
using Elden.Web.Helpers;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// İlan verme akışındaki (1f) açıklama ve fiyat önerileri.
///
/// Fiyat melez üretilir: aralık <em>veritabanından</em> gelir (benzer ilanların %25–%75'i),
/// model yalnızca o aralığın içinden bir nokta seçip tek cümlelik gerekçe yazar; aralığın
/// dışına çıkarsa burada kırpılır. Böylece rakam açıklanabilir kalır, dil doğal olur.
///
/// Modele ulaşılamazsa öneri üretilmez — ekran yalnızca hatayı söyler, uydurma metin yok.
/// </summary>
public class SuggestionService(EldenDbContext db, DraftService drafts, ILanguageModel model)
{
    /// <summary>Aralığın anlamlı sayılması için gereken en az benzer ilan sayısı.</summary>
    private const int MinimumSample = 5;

    /// <summary>İsteme konan örnek ilan sayısı — yerel model uzun bağlamda yavaşlıyor.</summary>
    private const int MaxComparables = 12;

    /// <summary>
    /// Aralığı hesaplarken okunan en fazla ilan; sınır aşılırsa en yeni ilanlar alınır.
    /// Ekranda gösterilen sayı da budur — hesabın gerçekten dayandığı ilan sayısı.
    /// </summary>
    private const int MaxPool = 500;

    /// <summary>İsteme konan örnek açıklama sayısı ve her birinin karakter sınırı.</summary>
    private const int MaxSampleTexts = 4;
    private const int MaxSampleTextLength = 400;

    /// <summary>Modelden dönen açıklamanın kabul edilen en uzun hâli.</summary>
    private const int MaxDescriptionLength = 1200;

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");

    public async Task<Result<DescriptionSuggestionDto>> SuggestDescriptionAsync(
        Guid sellerId, Guid? listingId, CancellationToken cancellationToken = default)
    {
        var draft = await drafts.FindDraftAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result<DescriptionSuggestionDto>.Failure("İlan bulunamadı.");
        }

        if (string.IsNullOrWhiteSpace(draft.Title) || draft.CategoryId is null)
        {
            return Result<DescriptionSuggestionDto>.Failure(
                "Önce bir başlık yaz ve kategori seç — öneri bunlara bakıyor.");
        }

        var category = await CategoryNameAsync(draft, cancellationToken);
        var comparables = await FindComparablesAsync(draft, category, cancellationToken);

        // Satıcının mevcut açıklaması künyeye girmez: yerini alacak metni ondan üretmek,
        // ikinci çağrıda modele kendi çıktısını geri okutur — öneri kendini tekrarlar.
        var facts = Describe(draft, category, includeNote: false);

        var prompt = new StringBuilder()
            .AppendLine("İlanın künyesi:")
            .AppendLine(facts)
            .AppendLine();

        // Benzer ilanların gerçek metinleri: katalogdaki dil tutsun diye örnek olarak konur.
        var samples = comparables.Rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Description) && IsReadable(r.Description!))
            .Take(MaxSampleTexts)
            .ToList();

        if (samples.Count > 0)
        {
            prompt
                .AppendLine("Başka satıcıların ilanlarından örnek metinler — yalnızca üslup içindir:")
                .AppendLine();

            foreach (var sample in samples)
            {
                prompt.Append("- ").AppendLine(Shorten(sample.Description!, MaxSampleTextLength));
            }

            prompt
                .AppendLine()
                .AppendLine("Bu örneklerdeki takas, garanti, kargo, kapora gibi şartlar başka ilanlara ait;")
                .AppendLine("senin yazdığın ilana taşıma. Yalnızca yukarıdaki künyede yazanları anlat.");
        }

        prompt
            .AppendLine()
            .AppendLine("""Şu şema ile cevap ver: {"aciklama": "<metin>"}""");

        var answer = await model.CompleteJsonAsync(DescriptionSystemPrompt, prompt.ToString(), cancellationToken);

        if (!answer.Succeeded || answer.Value is null)
        {
            return Result<DescriptionSuggestionDto>.Failure([.. answer.Errors]);
        }

        if (ReadString(answer.Value, "aciklama") is not { } description)
        {
            return Result<DescriptionSuggestionDto>.Failure("Model beklenen biçimde cevap vermedi. Tekrar dene.");
        }

        var cleaned = DropUnsupportedSentences(description.Trim(), facts);

        if (cleaned.Length == 0)
        {
            return Result<DescriptionSuggestionDto>.Failure("Öneri kullanılabilir bir metin vermedi. Tekrar dene.");
        }

        return Result<DescriptionSuggestionDto>.Success(
            new DescriptionSuggestionDto(Shorten(cleaned, MaxDescriptionLength), samples.Count));
    }

    public async Task<Result<PriceSuggestionDto>> SuggestPriceAsync(
        Guid sellerId, Guid? listingId, CancellationToken cancellationToken = default)
    {
        var draft = await drafts.FindDraftAsync(sellerId, listingId, cancellationToken);

        if (draft is null)
        {
            return Result<PriceSuggestionDto>.Failure("İlan bulunamadı.");
        }

        if (draft.CategoryId is null)
        {
            return Result<PriceSuggestionDto>.Failure("Önce kategori seç — fiyat önerisi benzer ilanlara bakıyor.");
        }

        var category = await CategoryNameAsync(draft, cancellationToken);
        var comparables = await FindComparablesAsync(draft, category, cancellationToken);
        var prices = comparables.Prices;

        if (prices.Count < MinimumSample)
        {
            return Result<PriceSuggestionDto>.Failure(
                "Bu ürüne benzer yeterli ilan yok; fiyatı sen belirle.");
        }

        var low = Percentile(prices, 0.25);
        var high = Percentile(prices, 0.75);
        var median = Percentile(prices, 0.50);

        var prompt = new StringBuilder()
            .AppendLine("İlanın künyesi:")
            .AppendLine(Describe(draft, category))
            .AppendLine()
            .AppendLine($"Benzer ilanlar ({comparables.Basis}, {prices.Count} ilan):");

        foreach (var row in comparables.Rows.Take(MaxComparables))
        {
            prompt.Append("- ").Append(Money(row.Price)).Append(" — ").AppendLine(Shorten(row.Summary, 120));
        }

        prompt
            .AppendLine()
            .AppendLine(
                $"Bu ilanların orta yarısı {Money(low)} ile {Money(high)} arasında, ortancası {Money(median)}.")
            .AppendLine($"Fiyatı {Money(low)} – {Money(high)} aralığından seç; aralığın dışına çıkma.")
            .AppendLine("""Şu şema ile cevap ver: {"fiyat": <tam sayı>, "gerekce": "<tek cümle>"}""");

        var answer = await model.CompleteJsonAsync(PriceSystemPrompt, prompt.ToString(), cancellationToken);

        if (!answer.Succeeded || answer.Value is null)
        {
            return Result<PriceSuggestionDto>.Failure([.. answer.Errors]);
        }

        if (ReadDecimal(answer.Value, "fiyat") is not { } suggested)
        {
            return Result<PriceSuggestionDto>.Failure("Model beklenen biçimde cevap vermedi. Tekrar dene.");
        }

        // Model aralığın dışına çıkabilir; rakamın hesabı veritabanında, son söz burada.
        var price = Math.Round(Math.Clamp(suggested, low, high), 0, MidpointRounding.AwayFromZero);
        var reason = ReadString(answer.Value, "gerekce")?.Trim();

        return Result<PriceSuggestionDto>.Success(new PriceSuggestionDto(
            price,
            low,
            high,
            median,
            prices.Count,
            string.IsNullOrWhiteSpace(reason) ? "Benzer ilanların orta yarısına göre." : Shorten(reason, 240),
            comparables.Basis));
    }

    // — karşılaştırma kümesi —

    /// <summary>
    /// Benzer ilanlar: önce en dar eşleşme (aynı model, aynı depolama / aynı marka-model ve
    /// yakın model yılı) denenir, örnek yetmezse kademe kademe genişletilir. Kendi ilanı
    /// ve taslaklar dışarıda kalır.
    /// </summary>
    private async Task<Comparables> FindComparablesAsync(
        Listing draft, string category, CancellationToken cancellationToken)
    {
        var pool = db.Listings
            .AsNoTracking()
            .Where(l => l.CategoryId == draft.CategoryId
                        && l.Id != draft.Id
                        && l.Status == ListingStatus.Yayinda
                        && l.Price > 0);

        var levels = Narrowings(pool, draft, category).ToList();

        for (var i = 0; i < levels.Count; i++)
        {
            var (filtered, basis) = levels[i];

            var rows = await filtered
                .OrderByDescending(l => l.PublishedAt ?? l.CreatedAt)
                .Take(MaxPool)
                .Select(l => new
                {
                    l.Title,
                    l.Price,
                    l.Description,
                    l.Condition,
                    Car = l.Car == null ? null : new { l.Car.ModelYear, l.Car.Km },
                    Phone = l.Phone == null ? null : new { l.Phone.StorageGb }
                })
                .ToListAsync(cancellationToken);

            // Son kademe kategori geneli: orada ne varsa odur, örnek azsa çağıran karar verir.
            if (rows.Count < MinimumSample && i < levels.Count - 1)
            {
                continue;
            }

            var items = rows
                .Select(r => new ComparableRow(
                    r.Price,
                    r.Description,
                    Summarize(r.Title, r.Condition, r.Car?.ModelYear, r.Car?.Km, r.Phone?.StorageGb)))
                .ToList();

            return new Comparables(items, items.Select(i => i.Price).OrderBy(p => p).ToList(), basis);
        }

        return new Comparables([], [], category);
    }

    /// <summary>Daraltma kademeleri: en dar eşleşmeden kategori geneline.</summary>
    private static IEnumerable<(IQueryable<Listing> Query, string Basis)> Narrowings(
        IQueryable<Listing> pool, Listing draft, string category)
    {
        if (draft.Phone is { } phone)
        {
            // Eşleşme ModelSlug üzerinden: aktarılan katalog ModelKey'i tireli yazıyor
            // ("IPHONE-13"), akış ise yazılanı büyütüyor ("IPHONE 13") — slug ikisinde de aynı.
            if (phone.StorageGb is { } storage)
            {
                yield return (
                    pool.Where(l => l.Phone!.ModelSlug == phone.ModelSlug && l.Phone.StorageGb == storage),
                    $"{phone.Brand} {phone.Model} {storage} GB");
            }

            yield return (pool.Where(l => l.Phone!.ModelSlug == phone.ModelSlug), $"{phone.Brand} {phone.Model}");
            yield return (pool.Where(l => l.Phone!.BrandKey == phone.BrandKey), phone.Brand);
        }
        else if (draft.Car is { } car)
        {
            // Yıl ±2, kilometre ±%40: aynı modelin çok farklı yaşta/kilometreli örnekleri
            // aynı fiyat aralığında değil.
            var kmLow = (int)(car.Km * 0.6);
            var kmHigh = (int)(car.Km * 1.4);

            yield return (
                pool.Where(l => l.Car!.BrandKey == car.BrandKey
                                && l.Car.Model == car.Model
                                && l.Car.ModelYear >= car.ModelYear - 2
                                && l.Car.ModelYear <= car.ModelYear + 2
                                && (car.Km <= 0 || (l.Car.Km >= kmLow && l.Car.Km <= kmHigh))),
                $"{car.Brand} {car.Model}, {car.ModelYear} ±2 yıl");

            yield return (
                pool.Where(l => l.Car!.BrandKey == car.BrandKey && l.Car.Model == car.Model),
                $"{car.Brand} {car.Model}");

            yield return (pool.Where(l => l.Car!.BrandKey == car.BrandKey), car.Brand);
        }

        yield return (pool, category);
    }

    /// <summary>Taslak yükleyicisi kategoriyi getirmiyor; ad tek sorguyla okunur.</summary>
    private async Task<string> CategoryNameAsync(Listing draft, CancellationToken cancellationToken) =>
        await db.Categories
            .AsNoTracking()
            .Where(c => c.Id == draft.CategoryId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? "Aynı kategori";

    private record ComparableRow(decimal Price, string? Description, string Summary);

    private record Comparables(IReadOnlyList<ComparableRow> Rows, IReadOnlyList<decimal> Prices, string Basis);

    // — istem parçaları —

    private const string DescriptionSystemPrompt = """
        Sen Türkçe bir ikinci el pazaryerinin ilan yazarısın. Sana verilen künyeye bakarak
        ilan açıklaması yazarsın. Kurallar:
        - Birinci tekil kişi kullanma; "ben", "benim", "kullandım", "satıyorum" gibi
          satıcının ağzından cümleler yazma. Alıcıya doğrudan hitap etme.
        - Kısa, doğal ve nesnel ilan dili kullan. "Temiz kullanıldı.", "Sıfır ayarında.",
          "Bakımları yapıldı." gibi net cümle kalıplarını yalnızca künyedeki bilgiler
          gerçekten destekliyorsa kullan; desteklemiyorsa durum veya bakım uydurma.
        - Ürünü ve öne çıkan özelliklerini kısa cümlelerle anlat. Soru sormaya çağıran,
          satış baskısı kuran veya gereksiz övgü içeren kapanış cümlesi yazma.
        - 35-80 kelime, düz metin; başlık, madde işareti ya da emoji koyma.
        - Yalnızca künyedeki bilgileri anlat. Özellik uydurma.
        - Künyede geçmeyen hiçbir şart yazma: takas, garanti, kargo, pazarlık, kapora,
          ödeme biçimi, teslim yeri ve zamanı senin uyduracağın şeyler değil.
        - Fiyat, telefon numarası, adres ya da bağlantı yazma.
        - Örnek metinler yalnızca üslup içindir; oradan cümle kopyalama.
        Yalnızca JSON döndür.
        """;

    private const string PriceSystemPrompt = """
        Sen Türkçe bir ikinci el pazaryerinin fiyat danışmanısın. Sana verilen benzer ilanlara
        bakarak bu ilan için bir fiyat seçersin. Kurallar: fiyatı verilen aralığın içinden seç;
        ürünün durumu, yaşı ve kilometresi aralığın neresinde durduğunu belirlesin; gerekçe tek
        cümle, Türkçe ve samimi "sen" dilinde olsun. Yalnızca JSON döndür.
        """;

    /// <param name="includeNote">
    /// Satıcının yazdığı açıklama künyeye eklensin mi? Fiyat isteminde yardımcı olur;
    /// açıklama isteminde eklenmez — üretilecek metin onun yerine geçecek.
    /// </param>
    private static string Describe(Listing draft, string category, bool includeNote = true)
    {
        var lines = new List<string>
        {
            $"Başlık: {draft.Title}",
            $"Kategori: {category}"
        };

        if (draft.Condition is { } condition)
        {
            lines.Add($"Ürün durumu: {Turkish.Condition(condition)}");
        }

        if (draft.Phone is { } phone)
        {
            lines.Add($"Marka/model: {phone.Brand} {phone.Model}");

            if (phone.StorageGb is { } storage)
            {
                lines.Add($"Depolama: {storage} GB");
            }

            if (phone.BatteryPctLow is { } low && phone.BatteryPctHigh is { } high)
            {
                lines.Add($"Batarya sağlığı: %{low}-%{high}");
            }

            lines.Add($"Garanti: {Turkish.Warranty(phone.Warranty)}");
        }

        if (draft.Car is { } car)
        {
            lines.Add($"Marka/seri/model: {string.Join(" / ", new[] { car.Brand, car.Series, car.Model }.Where(value => !string.IsNullOrWhiteSpace(value)))}");
            if (!string.IsNullOrWhiteSpace(car.Trim))
            {
                lines.Add($"Donanım: {car.Trim}");
            }
            lines.Add($"Model yılı: {car.ModelYear}");
            lines.Add($"Kilometre: {car.Km.ToString("N0", TurkishCulture)} km");
            lines.Add($"Yakıt/vites: {Turkish.Fuel(car.Fuel, car.HasLpg)} / {car.Transmission}");
            lines.Add($"Kasa/renk: {car.BodyType}, {car.Color}");
            lines.Add(car.HasHeavyDamageRecord ? "Ağır hasar kayıtlı: evet" : "Ağır hasar kayıtlı: hayır");
            lines.Add(car.AcceptsTradeIn ? "Takas: evet" : "Takas: hayır");
        }

        if (!string.IsNullOrWhiteSpace(draft.City))
        {
            lines.Add($"Konum: {draft.District}, {draft.City}");
        }

        if (includeNote && !string.IsNullOrWhiteSpace(draft.Description))
        {
            lines.Add($"Satıcının notu: {Shorten(draft.Description, MaxSampleTextLength)}");
        }

        return string.Join('\n', lines);
    }

    private static string Summarize(
        string title, ListingCondition? condition, int? modelYear, int? km, int? storageGb)
    {
        var parts = new List<string> { title };

        if (modelYear is { } year)
        {
            parts.Add($"{year}");
        }

        if (km is { } kilometers and > 0)
        {
            parts.Add($"{kilometers.ToString("N0", TurkishCulture)} km");
        }

        if (storageGb is { } storage)
        {
            parts.Add($"{storage} GB");
        }

        if (condition is { } value)
        {
            parts.Add(Turkish.Condition(value));
        }

        return string.Join(", ", parts);
    }

    // — yardımcılar —

    /// <summary>
    /// Aktarılan veride Türkçe harfler yer yer "?" olmuş ("Muyene yeni. 4 lastik s?f?r").
    /// Böyle metinler modele üslup örneği olarak verilmez.
    /// </summary>
    private static bool IsReadable(string text) => !text.Contains('?');

    /// <summary>
    /// Satıcı adına söz veremeyecek şartlar: künyede geçmiyorsa modelin uydurmasıdır.
    /// Örnek metinler letgo arşivinden geldiği için model bunları özellikle kapıyor.
    /// </summary>
    private static readonly string[] UnsupportedTerms =
        ["takas", "garanti", "kargo", "kapora", "pazarlık", "taksit", "senet", "iade"];

    /// <summary>
    /// Künyede karşılığı olmayan şartı geçen cümleyi atar. İstem bunu zaten yasaklıyor;
    /// burası ikinci kapı — yerel model kuralı her seferinde tutmuyor.
    /// </summary>
    private static string DropUnsupportedSentences(string text, string context)
    {
        var kept = System.Text.RegularExpressions.Regex
            .Split(text, @"(?<=[.!?…])\s+")
            .Where(sentence =>
            {
                var lower = sentence.ToLower(TurkishCulture);

                return !UnsupportedTerms.Any(term =>
                    lower.Contains(term, StringComparison.Ordinal)
                    && !context.Contains(term, StringComparison.OrdinalIgnoreCase));
            })
            .Select(sentence => sentence.Trim())
            .Where(sentence => sentence.Length > 0);

        return string.Join(' ', kept);
    }

    private static string Shorten(string text, int limit) =>
        text.Length <= limit ? text : text[..limit].TrimEnd() + "…";

    private static string Money(decimal value) => $"{value.ToString("N0", TurkishCulture)} TL";

    /// <summary>Model bazen sayıyı metin olarak ("18500 TL") döndürür; ikisi de okunur.</summary>
    private static decimal? ReadDecimal(string json, string property)
    {
        if (ReadProperty(json, property) is not { } element)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out var number))
        {
            return number;
        }

        var digits = new string((element.ValueKind == JsonValueKind.String ? element.GetString() ?? "" : "")
            .Where(char.IsDigit)
            .ToArray());

        return decimal.TryParse(digits, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static string? ReadString(string json, string property) =>
        ReadProperty(json, property) is { ValueKind: JsonValueKind.String } element ? element.GetString() : null;

    private static JsonElement? ReadProperty(string json, string property)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            return document.RootElement.ValueKind == JsonValueKind.Object
                   && document.RootElement.TryGetProperty(property, out var element)
                ? element.Clone()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Sıralı listede yüzdelik — <see cref="DraftService"/>'teki ipucuyla aynı hesap.</summary>
    private static decimal Percentile(IReadOnlyList<decimal> sorted, double percentile)
    {
        var index = (int)Math.Round((sorted.Count - 1) * percentile, MidpointRounding.AwayFromZero);

        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }
}
