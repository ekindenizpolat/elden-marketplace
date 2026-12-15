using Microsoft.AspNetCore.Identity;
using NetTopologySuite.Geometries;

namespace Elden.Web.Models;

/// <summary>Identity kullanıcısı. Satıcı profili (/satici/{username}) bu kayda bakar.</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    /// <summary>Profil fotoğrafının depo anahtarı.</summary>
    public string? AvatarKey { get; set; }

    public string? Bio { get; set; }

    public string? City { get; set; }
    public string? District { get; set; }

    /// <summary>Varsayılan ilan konumu — ilan verme akışında (1f) ön dolgu için.</summary>
    public Point? Location { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSeenAt { get; set; }

    /// <summary>SMS doğrulaması tamamlandı mı (PhoneNumberConfirmed ile birlikte kullanılır).</summary>
    public bool IsPhoneVerified { get; set; }

    /// <summary>Kayıt formundaki (2b) kampanya/fiyat düşüşü bildirimi onayı.</summary>
    public bool MarketingOptIn { get; set; }
}

/// <summary>Rol kaydı — "Admin", "Moderator".</summary>
public class ApplicationRole : IdentityRole<Guid>
{
    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName) : base(roleName)
    {
    }
}
