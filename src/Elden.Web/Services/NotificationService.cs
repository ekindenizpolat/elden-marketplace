using Elden.Web.Data;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Bildirimler (/bildirimler ve nav'daki zil).
///
/// Tek bir kanal: mesaj, fiyat değişikliği, ilanın başına gelenler ve yönetimin kararları
/// aynı listeye düşer. Ayrı ayrı rozetler (favorideki "yeni fiyat", mesajdaki okunmamış
/// sayısı) yerlerinde kalır — bunlar bulundukları ekranın kendi işaretidir; zil ise
/// kullanıcının hiçbir ekranı açmadan öğrenmesi gerekenleri toplar.
///
/// Bildirim yazmak asıl işi <b>bloke etmez</b>: mesaj gönderilmişse gönderilmiştir,
/// bildirimi yazılamadıysa mesaj geri alınmaz (bkz. <see cref="PushAsync"/>).
/// </summary>
public class NotificationService(EldenDbContext db, ILogger<NotificationService> logger)
{
    /// <summary>Listede tek seferde gösterilen bildirim sayısı.</summary>
    public const int PageSize = 50;

    /// <summary>Rozetteki sayının üst sınırı — üstü "99+" yazılır.</summary>
    public const int BadgeCap = 99;

    /// <summary>
    /// Bir kullanıcıya bildirim yazar.
    /// </summary>
    /// <param name="collapse">
    /// Aynı türden, aynı adrese giden ve <b>henüz okunmamış</b> bir bildirim varsa yenisi
    /// açılmaz, var olan tazelenir. Mesajlaşma bunu kullanır: on mesaj atan bir alıcı
    /// zilde on satır bırakmamalı, tek satır "3 yeni mesaj" demeli.
    /// </param>
    public async Task<Notification?> PushAsync(
        Guid userId,
        NotificationKind kind,
        string title,
        string? body = null,
        string? url = null,
        Guid? listingId = null,
        bool collapse = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var now = DateTime.UtcNow;

            if (collapse && url is not null)
            {
                var existing = await db.Notifications
                    .Where(n => n.UserId == userId
                                && n.ReadAt == null
                                && n.Kind == kind
                                && n.Url == url)
                    .OrderByDescending(n => n.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (existing is not null)
                {
                    existing.Title = title;
                    existing.Body = body;
                    existing.CreatedAt = now;

                    await db.SaveChangesAsync(cancellationToken);

                    return existing;
                }
            }

            var notification = new Notification
            {
                UserId = userId,
                Kind = kind,
                Title = title,
                Body = body,
                Url = url,
                ListingId = listingId,
                CreatedAt = now
            };

            db.Notifications.Add(notification);
            await db.SaveChangesAsync(cancellationToken);

            return notification;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Bildirim yan üründür: yazılamaması, onu doğuran işlemi (mesaj, fiyat
            // değişikliği, askı) geri almak için sebep değil.
            logger.LogError(exception, "Bildirim yazılamadı — kullanıcı {UserId}, tür {Kind}", userId, kind);

            return null;
        }
    }

    /// <summary>
    /// Aynı bildirimi birden çok kişiye yazar (favorileyenler, aynı ilanı konuşanlar).
    /// Tek <c>SaveChanges</c> ile gider: kalabalık favori listesinde satır başına sorgu pahalı.
    /// </summary>
    public async Task<int> PushManyAsync(
        IReadOnlyCollection<Guid> userIds,
        NotificationKind kind,
        string title,
        string? body = null,
        string? url = null,
        Guid? listingId = null,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return 0;
        }

        try
        {
            var now = DateTime.UtcNow;

            db.Notifications.AddRange(userIds.Distinct().Select(userId => new Notification
            {
                UserId = userId,
                Kind = kind,
                Title = title,
                Body = body,
                Url = url,
                ListingId = listingId,
                CreatedAt = now
            }));

            return await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Toplu bildirim yazılamadı — tür {Kind}", kind);

            return 0;
        }
    }

    /// <summary>Zil rozeti. Sayı <see cref="BadgeCap"/> ile sınırlanmaz, biçimleme ekranın işi.</summary>
    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, cancellationToken);

    /// <summary>
    /// Bildirim listesi. <paramref name="onlyUnread"/> true ise yalnızca okunmamışlar —
    /// ekrandaki "Okunmamış" sekmesi.
    /// </summary>
    public async Task<NotificationListViewModel> GetAsync(
        Guid userId, bool onlyUnread = false, CancellationToken cancellationToken = default)
    {
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);

        var unread = await mine.CountAsync(n => n.ReadAt == null, cancellationToken);

        var rows = await (onlyUnread ? mine.Where(n => n.ReadAt == null) : mine)
            .OrderByDescending(n => n.CreatedAt)
            .Take(PageSize)
            .Select(n => new NotificationRowDto(
                n.Id, n.Kind, n.Title, n.Body, n.Url, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(cancellationToken);

        return new NotificationListViewModel(rows, unread, onlyUnread);
    }

    /// <summary>Bildirimin hedef adresi — tıklandığında yönlendirilecek yer.</summary>
    public Task<string?> GetUrlAsync(
        Guid userId, Guid notificationId, CancellationToken cancellationToken = default) =>
        db.Notifications
            .AsNoTracking()
            .Where(n => n.Id == notificationId && n.UserId == userId)
            .Select(n => n.Url)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Tek satır okundu — kullanıcı bildirime tıkladığında.</summary>
    public Task<int> MarkReadAsync(
        Guid userId, Guid notificationId, CancellationToken cancellationToken = default) =>
        db.Notifications
            .Where(n => n.Id == notificationId && n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), cancellationToken);

    /// <summary>"Tümünü okundu işaretle".</summary>
    public Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), cancellationToken);
}
