namespace Elden.DataImport;

/// <summary>
/// CSV satırları ham metin olarak okunur; boş hücrelerin ayrımı (0 mı, yok mu) kaybolmasın diye
/// dönüşüm <see cref="Parse"/> içinde açıkça yapılır.
/// </summary>
public class CarCsvRow
{
    public string ListingId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Brand { get; set; } = "";
    public string BrandKey { get; set; } = "";
    public string Model { get; set; } = "";
    public string Trim { get; set; } = "";
    public string ModelYear { get; set; } = "";
    public string Km { get; set; } = "";
    public string Price { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Fuel { get; set; } = "";
    public string Transmission { get; set; } = "";
    public string BodyType { get; set; } = "";
    public string Color { get; set; } = "";
    public string Drivetrain { get; set; } = "";
    public string Lpg { get; set; } = "";
    public string ConditionScore { get; set; } = "";
    public string PanelsDeclared { get; set; } = "";
    public string PanelsOriginal { get; set; } = "";
    public string PanelsPainted { get; set; } = "";
    public string PanelsLocallyPainted { get; set; } = "";
    public string PanelsReplaced { get; set; } = "";
    public string DamageRecord { get; set; } = "";
    public string HeavyDamageRecord { get; set; } = "";
    public string LienStatus { get; set; } = "";
    public string Warranty { get; set; } = "";
    public string TradeIn { get; set; } = "";
    public string PlateType { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string Lat { get; set; } = "";
    public string Lon { get; set; } = "";
    public string SellerType { get; set; } = "";
    public string SellerRating { get; set; } = "";
    public string IsPlusSeller { get; set; } = "";
    public string CreatedAtUtc { get; set; } = "";
    public string ViewCount { get; set; } = "";
    public string FavoriteCount { get; set; } = "";
    public string ImageCount { get; set; } = "";
    public string HasVideo { get; set; } = "";
    public string Description { get; set; } = "";
}

public class PhoneCsvRow
{
    public string ListingId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public string Brand { get; set; } = "";
    public string BrandKey { get; set; } = "";
    public string Model { get; set; } = "";
    public string ModelKey { get; set; } = "";
    public string ModelSlug { get; set; } = "";
    public string Color { get; set; } = "";
    public string Price { get; set; } = "";
    public string Currency { get; set; } = "";
    public string StorageGb { get; set; } = "";
    public string StorageLabel { get; set; } = "";
    public string ScreenInches { get; set; } = "";
    public string BatteryMah { get; set; } = "";
    public string FastChargeW { get; set; } = "";
    public string CameraMp { get; set; } = "";
    public string Has5g { get; set; } = "";
    public string WirelessCharging { get; set; } = "";
    public string Supports45g { get; set; } = "";
    public string ConditionKey { get; set; } = "";
    public string ConditionScore { get; set; } = "";
    public string BatteryHealth { get; set; } = "";
    public string BatteryScore { get; set; } = "";
    public string BatteryPctLow { get; set; } = "";
    public string BatteryPctHigh { get; set; } = "";
    public string Warranty { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string Lat { get; set; } = "";
    public string Lon { get; set; } = "";
    public string SellerType { get; set; } = "";
    public string SellerRating { get; set; } = "";
    public string IsPlusSeller { get; set; } = "";
    public string CreatedAtUtc { get; set; } = "";
    public string ViewCount { get; set; } = "";
    public string FavoriteCount { get; set; } = "";
    public string ImageCount { get; set; } = "";
    public string HasVideo { get; set; } = "";
    public string Description { get; set; } = "";
}

public class ComputerCsvRow
{
    public string ListingId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Brand { get; set; } = "";
    public string BrandKey { get; set; } = "";
    public string BrandSlug { get; set; } = "";
    public string Price { get; set; } = "";
    public string Currency { get; set; } = "";
    public string RamGb { get; set; } = "";
    public string RamLabel { get; set; } = "";
    public string ScreenInches { get; set; } = "";
    public string PartType { get; set; } = "";
    public string PartTypeLabel { get; set; } = "";
    public string Connection { get; set; } = "";
    public string CapacityGb { get; set; } = "";
    public string ConditionKey { get; set; } = "";
    public string ConditionScore { get; set; } = "";
    public string Warranty { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string Lat { get; set; } = "";
    public string Lon { get; set; } = "";
    public string SellerType { get; set; } = "";
    public string SellerRating { get; set; } = "";
    public string IsPlusSeller { get; set; } = "";
    public string CreatedAtUtc { get; set; } = "";
    public string ViewCount { get; set; } = "";
    public string FavoriteCount { get; set; } = "";
    public string ImageCount { get; set; } = "";
    public string HasVideo { get; set; } = "";
    public string Description { get; set; } = "";
}
