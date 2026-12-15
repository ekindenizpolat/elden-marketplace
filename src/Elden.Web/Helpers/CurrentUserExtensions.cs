using System.Security.Claims;

namespace Elden.Web.Helpers;

/// <summary>
/// Oturumdaki kullanıcının kimliği. Identity kimliği <see cref="ClaimTypes.NameIdentifier"/>
/// talebinde Guid metni olarak taşır; denetleyiciler ve hub aynı okumayı kullansın diye burada.
/// </summary>
public static class CurrentUserExtensions
{
    public static Guid? UserId(this ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>[Authorize] ile korunan uçlar için: kimlik yoksa akış zaten buraya gelmemeliydi.</summary>
    public static Guid RequireUserId(this ClaimsPrincipal? principal) =>
        principal.UserId() ?? throw new InvalidOperationException("Oturum yok.");
}
