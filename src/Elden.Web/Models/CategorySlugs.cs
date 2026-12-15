namespace Elden.Web.Models;

/// <summary>
/// Kategori ağacında uygulama tarafından bilinen sabit yollar. Otomobil, telefon ve bilgisayar
/// dallarının kendilerine ait tiplenmiş detay tabloları vardır.
/// </summary>
public static class CategorySlugs
{
    public const string Vehicles = "vasita";
    public const string Cars = "vasita/otomobil";

    public const string Electronics = "elektronik";
    public const string Phones = "elektronik/telefon";
    public const string AndroidPhones = "elektronik/telefon/android";
    public const string IPhones = "elektronik/telefon/iphone";
    public const string Computers = "elektronik/bilgisayar";
    public const string DesktopComputers = "elektronik/bilgisayar/masaustu";
    public const string LaptopComputers = "elektronik/bilgisayar/dizustu";
    public const string ComputerComponents = "elektronik/bilgisayar/bilesenler";
}
