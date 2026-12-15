using System.Globalization;
using Elden.Web.ViewModels;

namespace Elden.Web.Helpers;

/// <summary>Model → /ara?… adresi. Filtre çipleri, sıralama ve sayfalama aynı üreticiyi kullanır.</summary>
public static class SearchUrl
{
    public static string Build(SearchViewModel model, int? page = null)
    {
        var parts = new List<string>();

        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add($"{key}={Uri.EscapeDataString(value)}");
            }
        }

        Add("q", model.Text);
        Add("kategori", model.CategorySlug);
        Add("min", model.MinPrice?.ToString(CultureInfo.InvariantCulture));
        Add("max", model.MaxPrice?.ToString(CultureInfo.InvariantCulture));

        foreach (var condition in model.Conditions)
        {
            Add("durum", ((int)condition).ToString());
        }

        // Konum adreste hep taşınır: paylaşılan bağlantı gönderenin gördüğü sonucu göstersin.
        // "Tüm Türkiye" de yazılır — yoksa adresi açan kişinin kendi kayıtlı konumu uygulanırdı.
        if (model.Nationwide)
        {
            Add("konum", UserLocation.NationwideKey);
        }
        else
        {
            // Her konum ayrı bir "konum" değeri: "İzmir" ilin tamamı, "İstanbul|Kadıköy" tek ilçe.
            foreach (var location in model.Locations)
            {
                Add("konum", location.ToQueryValue());
            }
        }

        Add("km", model.DistanceKm?.ToString(CultureInfo.InvariantCulture));
        Add("puan", model.MinSellerRating?.ToString(CultureInfo.InvariantCulture));

        if (model.IndividualOnly)
        {
            Add("bireysel", "true");
        }

        // — kategoriye özel filtreler —
        var category = model.Category;

        foreach (var brand in category.Brands ?? [])
        {
            Add("marka", brand);
        }

        Add("ilantarihi", model.RecentDays?.ToString());

        foreach (var modelName in category.Models ?? [])
        {
            Add("model", modelName);
        }

        foreach (var series in category.CarSeries ?? [])
        {
            Add("seri", series);
        }

        foreach (var trim in category.CarTrims ?? [])
        {
            Add("donanim", trim);
        }

        foreach (var bodyType in category.BodyTypes ?? [])
        {
            Add("kasa", bodyType);
        }

        foreach (var color in category.Colors ?? [])
        {
            Add("renk", color);
        }

        foreach (var plateType in category.PlateTypes ?? [])
        {
            Add("plaka", plateType);
        }

        foreach (var size in category.StorageGb ?? [])
        {
            Add("depolama", size.ToString());
        }

        foreach (var size in category.RamGb ?? [])
        {
            Add("ram", size.ToString());
        }

        foreach (var size in category.ScreenInches ?? [])
        {
            Add("ekran", size.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var partType in category.PartTypes ?? [])
        {
            Add("bilesenturu", partType);
        }

        Add("garanti", category.ComputerWarranty?.ToString().ToLowerInvariant());

        Add("batarya", category.MinBatteryPct?.ToString());

        if (category.Only5g)
        {
            Add("5g", "true");
        }

        Add("yilmin", category.MinYear?.ToString());
        Add("yilmax", category.MaxYear?.ToString());
        Add("kilometremin", category.MinKm?.ToString());
        Add("kilometre", category.MaxKm?.ToString());

        foreach (var fuel in category.Fuels ?? [])
        {
            Add("yakit", ((int)fuel).ToString());
        }

        if (category.PetrolLpg)
        {
            Add("benzinlpg", "true");
        }

        foreach (var transmission in category.Transmissions ?? [])
        {
            Add("vites", ((int)transmission).ToString());
        }

        if (category.NoDamageRecord)
        {
            Add("hasarsiz", "true");
        }

        Add("agirhasar", category.HeavyDamageRecord?.ToString().ToLowerInvariant());

        if (model.Sort != ListingSort.EnYeni)
        {
            Add("sirala", ((int)model.Sort).ToString());
        }

        if (model.View == "liste")
        {
            Add("gorunum", "liste");
        }

        var effectivePage = page ?? (model.Page > 1 ? model.Page : null);

        if (effectivePage is > 1)
        {
            Add("sayfa", effectivePage.Value.ToString());
        }

        return parts.Count == 0 ? "/ara" : "/ara?" + string.Join("&", parts);
    }
}
