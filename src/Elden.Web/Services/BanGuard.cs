using Elden.Web.Data;
using Elden.Web.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Elden.Web.Services;

/// <summary>Yürürlükteki askının kullanıcıya gösterilen yüzü.</summary>
public record ActiveBan(string Reason, DateTime BannedAt, DateTime? ExpiresAt);

/// <summary>
/// "Bu kullanıcı askıda mı?" sorusunun tek cevap yeri.
///
/// Soru her istekte sorulduğu için cevap kısa süre önbellekte tutulur; askı konulduğunda
/// ve kaldırıldığında kayıt <see cref="Forget"/> ile düşürülür, yani karar anında geçerli
/// olur. Önbellek yalnızca uygulama örneği başınadır — birden çok örnekte en fazla
/// <see cref="Lifetime"/> kadar gecikir.
/// </summary>
public class BanGuard(EldenDbContext db, IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    /// <summary>"Askı yok" cevabı da önbelleğe girmeli; null doğrudan saklanamaz.</summary>
    private sealed record BanState(ActiveBan? Ban);

    private static string Key(Guid userId) => $"ban:{userId}";

    public async Task<ActiveBan?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(Key(userId), out BanState? cached) && cached is not null)
        {
            return cached.Ban;
        }

        var now = DateTime.UtcNow;

        var ban = await db.UserBans
            .AsNoTracking()
            .Where(b => b.UserId == userId
                        && b.LiftedAt == null
                        && (b.ExpiresAt == null || b.ExpiresAt > now))
            .OrderByDescending(b => b.BannedAt)
            .Select(b => new ActiveBan(b.Reason, b.BannedAt, b.ExpiresAt))
            .FirstOrDefaultAsync(cancellationToken);

        cache.Set(Key(userId), new BanState(ban), Lifetime);

        return ban;
    }

    /// <summary>Askı konduğunda/kaldırıldığında çağrılır — karar bir sonraki isteğe yetişsin.</summary>
    public void Forget(Guid userId) => cache.Remove(Key(userId));
}

/// <summary>
/// Askıya alınmış kullanıcıyı uygulamanın geri kalanından ayırır.
///
/// Oturum kapatılmaz: kapatılsaydı kullanıcı yalnızca "giriş yapamıyorum" görürdü,
/// sebebini de itiraz yolunu da bulamazdı. Bunun yerine her istek engellendi ekranına
/// düşer; açık kalan tek kapı destek talebi ve çıkıştır.
/// </summary>
public class BanEnforcementMiddleware(RequestDelegate next)
{
    /// <summary>Askıdayken de açık kalan yollar: gerekçe, itiraz ve çıkış.</summary>
    private static readonly string[] Allowed = ["/engellendi", "/destek", "/cikis", "/admin"];

    /// <summary>Statik dosyalar hiçbir zaman engellenmez — engellendi ekranı da onları kullanıyor.</summary>
    private static readonly string[] Static = ["/css", "/js", "/images", "/fonts", "/icons", "/yuklenen", "/lib"];

    public async Task InvokeAsync(HttpContext context, BanGuard bans)
    {
        var path = context.Request.Path;

        if (context.User.Identity?.IsAuthenticated != true
            || Static.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            || Allowed.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            await next(context);

            return;
        }

        if (context.User.UserId() is { } userId
            && await bans.GetAsync(userId, context.RequestAborted) is not null)
        {
            context.Response.Redirect("/engellendi");

            return;
        }

        await next(context);
    }
}
