namespace Elden.Web.Models;

/// <summary>İlan durumu (ürünün fiziksel hâli).</summary>
public enum ListingCondition
{
    Sifir = 0,
    SifirAyarinda = 1,
    AzKullanilmis = 2,
    IyiDurumda = 3,
    Yipranmis = 4,
    IkinciEl = 5
}

/// <summary>İlanın yayın yaşam döngüsü.</summary>
public enum ListingStatus
{
    Taslak = 0,
    Yayinda = 1,
    Satildi = 2,
    SuresiDoldu = 3,
    Reddedildi = 4
}

/// <summary>Teslimat tercihi — platform kargo sağlamaz, yalnızca beyandır.</summary>
public enum DeliveryOption
{
    Elden = 0,
    Kargo = 1,
    Ikisi = 2
}
