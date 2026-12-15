using System.Globalization;
using Elden.Web.Models;

namespace Elden.DataImport;

/// <summary>CSV hücrelerini domain tiplerine çevirir. Bilinmeyen değer geldiğinde sessizce yutmaz.</summary>
public static class Parse
{
    private static readonly CultureInfo Csv = CultureInfo.InvariantCulture;

    public static string? Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static int Int(string value) => int.Parse(value, Csv);

    public static int? NullableInt(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : (int)decimal.Parse(value, Csv);

    public static decimal Decimal(string value) => decimal.Parse(value, Csv);

    public static decimal? NullableDecimal(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : decimal.Parse(value, Csv);

    public static bool? NullableBool(string value) => value.ToLowerInvariant() switch
    {
        "true" => true,
        "false" => false,
        "" => null,
        _ => throw new FormatException($"Beklenmeyen bool değeri: '{value}'")
    };

    public static bool Bool(string value) => NullableBool(value) ?? false;

    /// <summary>"Var"/"Yok" ve "Evet"/"Hayır" bayrakları.</summary>
    public static bool Flag(string value) => value.Trim() switch
    {
        "Var" or "Evet" => true,
        "Yok" or "Hayır" or "" => false,
        _ => throw new FormatException($"Beklenmeyen bayrak: '{value}'")
    };

    public static DateTime Utc(string value) =>
        DateTime.Parse(value, Csv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    public static FuelType Fuel(string value) => value switch
    {
        "Benzin" => FuelType.Benzin,
        "Dizel" => FuelType.Dizel,
        "Elektrik" => FuelType.Elektrik,
        "Hibrit" => FuelType.Hibrit,
        _ => throw new FormatException($"Bilinmeyen yakıt: '{value}'")
    };

    public static TransmissionType Transmission(string value) => value switch
    {
        "Manuel" => TransmissionType.Manuel,
        "Otomatik" => TransmissionType.Otomatik,
        _ => throw new FormatException($"Bilinmeyen vites: '{value}'")
    };

    public static DrivetrainType Drivetrain(string value) => value switch
    {
        "Önden Çekiş" => DrivetrainType.OndenCekis,
        "Arkadan İtiş" => DrivetrainType.ArkadanItis,
        "4 Çeker" => DrivetrainType.DortCeker,
        "Diğer" => DrivetrainType.Diger,
        _ => throw new FormatException($"Bilinmeyen çekiş: '{value}'")
    };

    public static PlateType Plate(string value) => value switch
    {
        "TR Plaka" => PlateType.TrPlaka,
        "MA Plaka" => PlateType.MaPlaka,
        "Yabancı Plaka" => PlateType.YabanciPlaka,
        _ => throw new FormatException($"Bilinmeyen plaka: '{value}'")
    };

    /// <summary>Telefon kaynağındaki durum anahtarı ilan durumuna birebir oturur.</summary>
    public static ListingCondition Condition(string conditionKey) => conditionKey switch
    {
        "new" => ListingCondition.Sifir,
        "like_new" => ListingCondition.SifirAyarinda,
        "good" => ListingCondition.AzKullanilmis,
        "fair" => ListingCondition.IyiDurumda,
        "worn" => ListingCondition.Yipranmis,
        _ => throw new FormatException($"Bilinmeyen durum: '{conditionKey}'")
    };

    public static BatteryHealth? Battery(string value) => value switch
    {
        "" => null,
        "weak" => BatteryHealth.Zayif,
        "fair" => BatteryHealth.Orta,
        "good" => BatteryHealth.Iyi,
        "very_good" => BatteryHealth.CokIyi,
        "replaced" => BatteryHealth.Degistirilmis,
        _ => throw new FormatException($"Bilinmeyen batarya sağlığı: '{value}'")
    };

    public static PhoneWarrantyType Warranty(string value) => value switch
    {
        "none" or "" => PhoneWarrantyType.Yok,
        "distributor" => PhoneWarrantyType.Distributor,
        "importer" => PhoneWarrantyType.Ithalatci,
        _ => throw new FormatException($"Bilinmeyen garanti: '{value}'")
    };

    /// <summary>Bilgisayar kaynağında garanti yes/none; bileşenlerde çoğunlukla belirtilmemiş.</summary>
    public static bool? ComputerWarranty(string value) => value switch
    {
        "yes" => true,
        "none" => false,
        "" => null,
        _ => throw new FormatException($"Bilinmeyen bilgisayar garantisi: '{value}'")
    };
}
