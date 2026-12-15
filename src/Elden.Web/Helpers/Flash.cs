using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Elden.Web.Helpers;

/// <summary>
/// Yönlendirmeden sonra gösterilen tek satırlık geri bildirim.
///
/// Mesajın <b>türü</b> de taşınır: eskiden başarı ve başarısızlık aynı anahtara
/// yazılıyordu, ekran ikisini de onay ikonuyla basıyordu — "sepete eklenemedi" uyarısı
/// "eklendi" ile aynı görünüyordu.
/// </summary>
public static class Flash
{
    public const string MessageKey = "Flash";
    public const string KindKey = "FlashKind";

    public const string Success = "success";
    public const string Error = "error";
    public const string Info = "info";

    public static void Ok(ITempDataDictionary temp, string message) =>
        Set(temp, Success, message);

    public static void Fail(ITempDataDictionary temp, string message) =>
        Set(temp, Error, message);

    public static void Note(ITempDataDictionary temp, string message) =>
        Set(temp, Info, message);

    /// <summary>Sonuca göre iki metinden birini yazar — denetleyicilerin en sık ihtiyacı.</summary>
    public static void From(ITempDataDictionary temp, Result result, string success, string fallback) =>
        Set(temp,
            result.Succeeded ? Success : Error,
            result.Succeeded ? success : result.Errors.FirstOrDefault() ?? fallback);

    private static void Set(ITempDataDictionary temp, string kind, string message)
    {
        temp[MessageKey] = message;
        temp[KindKey] = kind;
    }
}
