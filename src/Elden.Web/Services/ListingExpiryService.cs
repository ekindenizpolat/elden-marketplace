using Elden.Web.Data;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Zamanı geçmiş şeyleri yayından düşürür. İki iş:
/// <list type="bullet">
///   <item>Süresi dolan ilanlar (<c>Listing.ExpiresAt</c>).</item>
///   <item>
///     Ek ilan hakkı bitince kotanın üstünde kalan ilanlar — bkz.
///     <see cref="CheckoutService.EnforceExpiredAllowancesAsync"/>.
///   </item>
/// </list>
///
/// Hangfire kurulunca oraya taşınır; o zamana kadar barındırılan servis yeter — saatte bir
/// çalışması kâfi.
/// </summary>
public class ListingExpiryService(IServiceScopeFactory scopes, ILogger<ListingExpiryService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        try
        {
            // Açılışta bir kez: uygulama kapalıyken dolan ilanlar beklemesin.
            do
            {
                try
                {
                    await SweepAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Arka plan işi uygulamayı düşürmez; bir sonraki turda tekrar denenir.
                    logger.LogError(exception, "İlan süresi dolumu işlenemedi.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Uygulama kapanırken zamanlayıcının iptal edilmesi beklenen kapanış yoludur.
        }
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<EldenDbContext>();
        var notifications = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var checkout = scope.ServiceProvider.GetRequiredService<CheckoutService>();

        await ExpireAsync(db, notifications, cancellationToken);

        var overQuota = await checkout.EnforceExpiredAllowancesAsync(cancellationToken);

        if (overQuota > 0)
        {
            logger.LogInformation(
                "{Count} ilan, ek ilan hakkı bittiği için yayından düşürüldü.", overQuota);
        }
    }

    private async Task ExpireAsync(
        EldenDbContext db, NotificationService notifications, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        // Kimlikler önce okunur: satıcıya haber verilecek, toplu UPDATE geriye satır döndürmüyor.
        var expiring = await db.Listings
            .AsNoTracking()
            .Where(l => l.Status == ListingStatus.Yayinda && l.ExpiresAt != null && l.ExpiresAt <= now)
            .Select(l => new { l.Id, l.SellerId, l.Title, l.Slug })
            .ToListAsync(cancellationToken);

        if (expiring.Count == 0)
        {
            return;
        }

        var ids = expiring.Select(l => l.Id).ToList();

        var expired = await db.Listings
            .Where(l => ids.Contains(l.Id) && l.Status == ListingStatus.Yayinda)
            .ExecuteUpdateAsync(
                s => s.SetProperty(l => l.Status, ListingStatus.SuresiDoldu)
                      .SetProperty(l => l.UpdatedAt, now),
                cancellationToken);

        logger.LogInformation("{Count} ilanın süresi doldu, yayından düşürüldü.", expired);

        foreach (var listing in expiring)
        {
            await notifications.PushAsync(
                listing.SellerId,
                NotificationKind.IlanYayindanKalkti,
                "İlanının süresi doldu",
                $"“{listing.Title}” yayından kalktı. İlanlarım ekranından tek dokunuşla "
                + "tekrar yayınlayabilirsin.",
                "/ilanlarim?durum=suresi-doldu",
                listing.Id,
                cancellationToken: cancellationToken);
        }
    }
}
