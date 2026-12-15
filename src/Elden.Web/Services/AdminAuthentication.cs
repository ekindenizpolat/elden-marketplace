namespace Elden.Web.Services;

public static class AdminAuthentication
{
    public const string Scheme = "PazarlaAdmin";
}

/// <summary>
/// Admin parolası kaynak koda yazılmaz. Geliştirmede user-secrets, sunucuda
/// Admin__Username ve Admin__Password ortam değişkenleri kullanılır.
/// </summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    public string Username { get; set; } = "";
    public string Password { get; set; } = "";

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);
}
