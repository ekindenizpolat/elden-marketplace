using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Elden.DataImport;
using Elden.Web.Models;
using Elden.Web.Helpers;
using Elden.Web.Data;
using Microsoft.EntityFrameworkCore;

// letgo'dan kazınmış CSV'leri veritabanına aktarır. Tekrar çalıştırılabilir:
// (Source, ExternalId) çifti zaten varsa o satır atlanır.
//
// Kullanım: dotnet run --project tools/Elden.DataImport [-- <veri-klasörü>]

var dataDirectory = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data");

dataDirectory = Path.GetFullPath(dataDirectory);

var connectionString = Environment.GetEnvironmentVariable("ELDEN_DB")
    ?? "Server=(localdb)\\EldenLocalDb;Database=Elden;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

const string Source = "letgo";

// İçe aktarılan ilanların ortak sahibi. Kaynakta gerçek satıcı kimliği yok;
// satıcıya ait kazınmış alanlar (puan, plus rozeti) ListingImport'ta durur.
var importSellerId = new Guid("00000000-0000-0000-0000-00000000e1de");

Console.WriteLine($"veri klasörü : {dataDirectory}");
Console.WriteLine($"veritabanı   : {connectionString}");

await using (var setup = CreateContext())
{
    await CategorySeeder.SeedAsync(setup);
    await LocationSeeder.SeedAsync(setup, dataDirectory);
    await EnsureImportSellerAsync(setup);

    Console.WriteLine($"il/ilçe      : {await setup.Provinces.CountAsync()} il, {await setup.Districts.CountAsync()} ilçe");
}

var categoryIds = await LoadCategoryIdsAsync();
var alreadyImported = await LoadImportedExternalIdsAsync();
Console.WriteLine($"mevcut kayıt : {alreadyImported.Count}");

var cars = ImportCars(Path.Combine(dataDirectory, "cars-detail.csv"));
var phones = ImportPhones(Path.Combine(dataDirectory, "phones-detail.csv"));
var computers = ImportComputers(Path.Combine(dataDirectory, "computers-detail.csv"));

await WriteAsync(cars, "otomobil");
await WriteAsync(phones, "telefon");
await WriteAsync(computers, "bilgisayar");

// Kaynak veri merkez ilçeleri il adıyla yazıyor ("Erzincan/Erzincan"); aktarımdan sonra
// resmî yazıma çekilir, yoksa bu ilanlar ilçe süzgecinden düşer.
await using (var fix = CreateContext())
{
    var fixes = await LocationSeeder.NormalizeListingsAsync(fix);

    Console.WriteLine();
    Console.WriteLine($"konum düzelt : {fixes.Rewritten} yeniden yazıldı, {fixes.Cleared} ilçe boşaltıldı"
                      + (fixes.UnknownProvince > 0 ? $", {fixes.UnknownProvince} bilinmeyen il" : ""));
}

await using (var report = CreateContext())
{
    Console.WriteLine();
    Console.WriteLine($"ilanlar      : {await report.Listings.CountAsync()}");
    Console.WriteLine($"otomobil     : {await report.CarDetails.CountAsync()}");
    Console.WriteLine($"telefon      : {await report.PhoneDetails.CountAsync()}");
    Console.WriteLine($"bilgisayar   : {await report.ComputerDetails.CountAsync()}");
}

EldenDbContext CreateContext()
{
    var options = new DbContextOptionsBuilder<EldenDbContext>()
        .UseSqlServer(connectionString, sql => sql.UseNetTopologySuite())
        .Options;

    return new EldenDbContext(options);
}

async Task EnsureImportSellerAsync(EldenDbContext db)
{
    if (await db.Users.AnyAsync(u => u.Id == importSellerId))
    {
        return;
    }

    db.Users.Add(new ApplicationUser
    {
        Id = importSellerId,
        UserName = "letgo-arsiv",
        NormalizedUserName = "LETGO-ARSIV",
        Email = "arsiv@elden.local",
        NormalizedEmail = "ARSIV@ELDEN.LOCAL",
        EmailConfirmed = true,
        DisplayName = "letgo arşivi",
        SecurityStamp = Guid.NewGuid().ToString(),
        ConcurrencyStamp = Guid.NewGuid().ToString()
    });

    await db.SaveChangesAsync();
}

async Task<Dictionary<string, Guid>> LoadCategoryIdsAsync()
{
    await using var db = CreateContext();
    return await db.Categories.ToDictionaryAsync(c => c.Slug, c => c.Id);
}

async Task<HashSet<string>> LoadImportedExternalIdsAsync()
{
    await using var db = CreateContext();
    var ids = await db.ListingImports
        .Where(i => i.Source == Source)
        .Select(i => i.ExternalId)
        .ToListAsync();

    return ids.ToHashSet(StringComparer.Ordinal);
}

IEnumerable<TRow> ReadCsv<TRow>(string path)
{
    var config = new CsvConfiguration(CultureInfo.InvariantCulture)
    {
        DetectColumnCountChanges = true,
        TrimOptions = TrimOptions.Trim
    };

    using var reader = new StreamReader(path, detectEncodingFromByteOrderMarks: true);
    using var csv = new CsvReader(reader, config);

    foreach (var record in csv.GetRecords<TRow>())
    {
        yield return record;
    }
}

Listing NewListing(
    string externalId,
    string url,
    string title,
    string description,
    string price,
    string city,
    string district,
    string lat,
    string lon,
    string createdAt,
    string viewCount,
    string favoriteCount,
    string imageCount,
    string hasVideo,
    string sellerType,
    string sellerRating,
    string isPlusSeller,
    Guid categoryId,
    ListingCondition? condition,
    DeliveryOption delivery)
{
    var created = Parse.Utc(createdAt);

    var listing = new Listing
    {
        Title = title,
        Description = Parse.Text(description) ?? title,
        Slug = Slug.From(title),
        Price = Parse.Decimal(price),
        Currency = "TRY",
        Condition = condition,
        Status = ListingStatus.Yayinda,
        Delivery = delivery,
        CategoryId = categoryId,
        SellerId = importSellerId,
        City = city,
        District = district,
        Location = Geo.CreatePoint(double.Parse(lon, CultureInfo.InvariantCulture), double.Parse(lat, CultureInfo.InvariantCulture)),
        ViewCount = Parse.Int(viewCount),
        CreatedAt = created,
        PublishedAt = created
    };

    listing.Import = new ListingImport
    {
        ListingId = listing.Id,
        Source = Source,
        ExternalId = externalId,
        ExternalUrl = url,
        SellerType = Parse.Text(sellerType),
        SellerRating = Parse.NullableDecimal(sellerRating),
        IsPlusSeller = Parse.Bool(isPlusSeller),
        FavoriteCount = Parse.Int(favoriteCount),
        ImageCount = Parse.Int(imageCount),
        HasVideo = Parse.Bool(hasVideo)
    };

    return listing;
}

List<Listing> ImportCars(string path)
{
    var categoryId = categoryIds[CategorySlugs.Cars];
    var listings = new List<Listing>();

    foreach (var row in ReadCsv<CarCsvRow>(path))
    {
        if (!alreadyImported.Add(row.ListingId))
        {
            continue;
        }

        var km = Parse.Int(row.Km);
        var score = Parse.Decimal(row.ConditionScore);

        // Kaynakta otomobil için durum anahtarı yok. ConditionScore bir boya/hasar
        // bütünlük puanı (1.000 = 13 parça orijinal), km'yi hiç hesaba katmıyor —
        // 5 kademeli durum etiketine çevirmek yanlış sonuç veriyor. Boş bırakılır.
        var listing = NewListing(
            row.ListingId, row.Url, row.Title, row.Description, row.Price,
            row.City, row.District, row.Lat, row.Lon, row.CreatedAtUtc,
            row.ViewCount, row.FavoriteCount, row.ImageCount, row.HasVideo,
            row.SellerType, row.SellerRating, row.IsPlusSeller,
            categoryId,
            condition: null,
            DeliveryOption.Elden);

        listing.Car = new CarDetail
        {
            ListingId = listing.Id,
            Brand = row.Brand,
            BrandKey = row.BrandKey,
            Model = row.Model,
            Trim = Parse.Text(row.Trim),
            ModelYear = Parse.Int(row.ModelYear),
            Km = km,
            Fuel = Parse.Fuel(row.Fuel),
            Transmission = Parse.Transmission(row.Transmission),
            Drivetrain = Parse.Drivetrain(row.Drivetrain),
            Plate = Parse.Plate(row.PlateType),
            BodyType = row.BodyType,
            Color = row.Color,
            HasLpg = Parse.Flag(row.Lpg),
            HasDamageRecord = Parse.Flag(row.DamageRecord),
            HasHeavyDamageRecord = Parse.Flag(row.HeavyDamageRecord),
            HasLien = Parse.Flag(row.LienStatus),
            HasWarranty = Parse.Flag(row.Warranty),
            AcceptsTradeIn = Parse.Flag(row.TradeIn),
            ConditionScore = score,
            PanelsDeclared = Parse.Int(row.PanelsDeclared),
            PanelsOriginal = Parse.Int(row.PanelsOriginal),
            PanelsPainted = Parse.Int(row.PanelsPainted),
            PanelsLocallyPainted = Parse.Int(row.PanelsLocallyPainted),
            PanelsReplaced = Parse.Int(row.PanelsReplaced)
        };

        listings.Add(listing);
    }

    return listings;
}

List<Listing> ImportPhones(string path)
{
    var android = categoryIds[CategorySlugs.AndroidPhones];
    var iphone = categoryIds[CategorySlugs.IPhones];
    var listings = new List<Listing>();

    foreach (var row in ReadCsv<PhoneCsvRow>(path))
    {
        if (!alreadyImported.Add(row.ListingId))
        {
            continue;
        }

        // 15001 = iPhone iOS Telefon, 15002 = Android Telefon
        var categoryId = row.CategoryId == "15001" ? iphone : android;

        var listing = NewListing(
            row.ListingId, row.Url, row.Title, row.Description, row.Price,
            row.City, row.District, row.Lat, row.Lon, row.CreatedAtUtc,
            row.ViewCount, row.FavoriteCount, row.ImageCount, row.HasVideo,
            row.SellerType, row.SellerRating, row.IsPlusSeller,
            categoryId,
            Parse.Condition(row.ConditionKey),
            DeliveryOption.Ikisi);

        listing.Phone = new PhoneDetail
        {
            ListingId = listing.Id,
            Brand = row.Brand,
            BrandKey = row.BrandKey,
            Model = row.Model,
            ModelKey = row.ModelKey,
            ModelSlug = row.ModelSlug,
            Color = row.Color,
            StorageGb = Parse.NullableInt(row.StorageGb),
            ScreenInches = Parse.NullableDecimal(row.ScreenInches),
            BatteryMah = Parse.NullableInt(row.BatteryMah),
            FastChargeW = Parse.NullableInt(row.FastChargeW),
            CameraMp = Parse.NullableDecimal(row.CameraMp),
            Has5g = Parse.NullableBool(row.Has5g),
            HasWirelessCharging = Parse.NullableBool(row.WirelessCharging),
            Supports45g = Parse.NullableBool(row.Supports45g),
            Warranty = Parse.Warranty(row.Warranty),
            ConditionScore = Parse.Decimal(row.ConditionScore),
            BatteryHealth = Parse.Battery(row.BatteryHealth),
            BatteryScore = Parse.NullableDecimal(row.BatteryScore),
            BatteryPctLow = Parse.NullableInt(row.BatteryPctLow),
            BatteryPctHigh = Parse.NullableInt(row.BatteryPctHigh)
        };

        listings.Add(listing);
    }

    return listings;
}

List<Listing> ImportComputers(string path)
{
    var categories = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        ["15020"] = categoryIds[CategorySlugs.LaptopComputers],
        ["15021"] = categoryIds[CategorySlugs.DesktopComputers],
        ["15037"] = categoryIds[CategorySlugs.ComputerComponents]
    };
    var listings = new List<Listing>();

    foreach (var row in ReadCsv<ComputerCsvRow>(path))
    {
        if (!alreadyImported.Add(row.ListingId))
        {
            continue;
        }

        if (!categories.TryGetValue(row.CategoryId, out var categoryId))
        {
            throw new FormatException(
                $"Bilinmeyen bilgisayar kategorisi: '{row.CategoryId}' ({row.Category})");
        }

        var listing = NewListing(
            row.ListingId, row.Url, row.Title, row.Description, row.Price,
            row.City, row.District, row.Lat, row.Lon, row.CreatedAtUtc,
            row.ViewCount, row.FavoriteCount, row.ImageCount, row.HasVideo,
            row.SellerType, row.SellerRating, row.IsPlusSeller,
            categoryId,
            Parse.Condition(row.ConditionKey),
            DeliveryOption.Ikisi);

        listing.Computer = new ComputerDetail
        {
            ListingId = listing.Id,
            Brand = row.Brand,
            BrandKey = row.BrandKey,
            RamGb = Parse.NullableInt(row.RamGb),
            ScreenInches = Parse.NullableDecimal(row.ScreenInches),
            PartType = Parse.Text(row.PartType),
            PartTypeLabel = Parse.Text(row.PartTypeLabel),
            Connection = Parse.Text(row.Connection),
            CapacityGb = Parse.NullableInt(row.CapacityGb),
            HasWarranty = Parse.ComputerWarranty(row.Warranty),
            ConditionScore = Parse.Decimal(row.ConditionScore)
        };

        listings.Add(listing);
    }

    return listings;
}

async Task WriteAsync(List<Listing> listings, string label)
{
    const int BatchSize = 500;
    var written = 0;

    for (var offset = 0; offset < listings.Count; offset += BatchSize)
    {
        var batch = listings.Skip(offset).Take(BatchSize).ToList();

        await using var db = CreateContext();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        db.Listings.AddRange(batch);
        await db.SaveChangesAsync();

        written += batch.Count;
        Console.Write($"\r{label,-9}: {written}/{listings.Count}");
    }

    Console.WriteLine($"\r{label,-9}: {written}/{listings.Count} tamam");
}
