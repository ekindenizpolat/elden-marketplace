using Elden.Web.ViewModels;

namespace Elden.Web.Helpers;

/// <summary>
/// <b>Geçici</b> konum seçimi — nav'daki seçici ve aramanın il/ilçe süzgeci buraya yazar.
/// "Şu an nereye bakıyorum" sorusunun cevabıdır: tarayıcı kapanınca biter, kullanıcının
/// kayıtlı adresine dokunmaz. Kalıcı konum profildedir (bkz.
/// <c>ProfileController.Update</c>, <c>LocationService.ResolveAsync</c>) — İzmir'e bakmak
/// için şehir değiştiren biri Ankara'da oturmaya devam eder.
///
/// Oturumsuz ziyaretçinin tek saklama yeri de burasıdır; onda kalıcı kopya yok.
///
/// Değer "İl|İlçe" biçiminde. Çerezin <b>yokluğu</b> "kullanıcı henüz seçmedi" demektir;
/// <see cref="EverywhereValue"/> ise "tüm Türkiye" diye bilinçli bir seçimdir — ikisi
/// ayrı tutulmazsa oturum açmış kullanıcının profilindeki il, "her yer" seçimini ezer.
/// </summary>
public static class LocationCookie
{
    public const string Name = "konum";

    private const string EverywhereValue = "-";

    /// <summary>
    /// Oturum çerezi: <c>MaxAge</c> <b>bilerek</b> verilmedi. Süre verilseydi geçici seçim
    /// aylarca sürer, kullanıcının profilindeki konumu sessizce gölgelerdi.
    /// </summary>
    private static CookieOptions Options(HttpRequest request) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        // Geliştirmede http üzerinden de çalışsın; üretimde HTTPS zorunlu olduğu için hep true.
        Secure = request.IsHttps,
        IsEssential = true
    };

    /// <summary>Seçim yapılmadıysa <c>null</c> döner — çağıran profildeki adrese düşebilsin.</summary>
    public static UserLocation? Read(HttpContext context)
    {
        // Aynı istekte yazılan çerez Request.Cookies'e düşmez: arama sütunundan konum
        // değiştirildiğinde nav'daki seçici bir istek geriden gelirdi. Yazan taraf değeri
        // Items'a da bıraktığı için seçici o sayfada da doğru konumu gösterir.
        if (context.Items.TryGetValue(Name, out var pending) && pending is UserLocation stashed)
        {
            return stashed;
        }

        if (!context.Request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value == EverywhereValue)
        {
            return UserLocation.Everywhere;
        }

        var parts = value.Split('|', 2);
        var city = parts[0].Trim();
        var district = parts.Length > 1 ? parts[1].Trim() : "";

        return string.IsNullOrWhiteSpace(city)
            ? UserLocation.Everywhere
            : new UserLocation(city, string.IsNullOrWhiteSpace(district) ? null : district);
    }

    public static void Write(HttpContext context, UserLocation location)
    {
        var value = location.IsEmpty
            ? EverywhereValue
            : location.HasDistrict ? $"{location.City}|{location.District}" : location.City!;

        context.Response.Cookies.Append(Name, value, Options(context.Request));

        // Aynı istekte okuyanlar için: yazılan çerez Request.Cookies'e düşmez, bu yüzden
        // değer Items'a da bırakılır (bkz. Read).
        context.Items[Name] = location;
    }
}
