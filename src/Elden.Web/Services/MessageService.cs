using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>Mesajlaşma (1h). Aynı gövde hem sayfadan hem SignalR hub'ından çağrılır.</summary>
public class MessageService(
    EldenDbContext db, AccountService accounts, ImageStorage storage, NotificationService notifications)
{
    /// <summary>Tek sayfada gösterilen mesaj sayısı — daha eskisi şimdilik yüklenmez.</summary>
    private const int MessageWindow = 200;

    /// <summary>En uzun mesaj gövdesi.</summary>
    private const int MaxBodyLength = 2000;

    /// <summary>
    /// Sohbet listesi (sol sütun). <paramref name="filter"/>: null = tümü,
    /// "alis" = alıcı olduklarım, "satis" = satıcı olduklarım.
    /// </summary>
    public async Task<IReadOnlyList<ConversationRowDto>> GetConversationsAsync(
        Guid userId, string? filter = null, CancellationToken cancellationToken = default)
    {
        var conversations = db.Conversations
            .AsNoTracking()
            .Where(c => c.BuyerId == userId || c.SellerId == userId);

        conversations = filter switch
        {
            "alis" => conversations.Where(c => c.BuyerId == userId),
            "satis" => conversations.Where(c => c.SellerId == userId),
            _ => conversations
        };

        var rows = await conversations
            .OrderByDescending(c => c.LastMessageAt)
            .Select(c => new
            {
                c.Id,
                c.BuyerId,
                c.SellerId,
                c.LastMessageAt,
                ListingTitle = c.Listing!.Title,
                ListingStatus = c.Listing.Status,
                CoverKey = c.Listing.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault(),
                LastBody = c.Messages.OrderByDescending(m => m.SentAt).Select(m => m.Body).FirstOrDefault(),
                Unread = c.Messages.Count(m => m.SenderId != userId && m.ReadAt == null)
            })
            .ToListAsync(cancellationToken);

        var counterpartIds = rows
            .Select(r => r.BuyerId == userId ? r.SellerId : r.BuyerId)
            .Distinct()
            .ToList();

        var users = await accounts.GetUserSummariesAsync(counterpartIds, cancellationToken);

        return rows
            .Select(r =>
            {
                var counterpartId = r.BuyerId == userId ? r.SellerId : r.BuyerId;
                var counterpart = users.GetValueOrDefault(counterpartId);

                return new ConversationRowDto(
                    r.Id,
                    counterpart?.DisplayName ?? "Kullanıcı",
                    counterpart?.Initials ?? "?",
                    r.ListingTitle,
                    r.CoverKey == null ? null : storage.GetUrl(r.CoverKey, ImageSize.Thumb),
                    r.LastBody ?? "Henüz mesaj yok",
                    r.LastMessageAt,
                    r.Unread,
                    r.BuyerId == userId,
                    r.ListingStatus);
            })
            .ToList();
    }

    /// <summary>Açık sohbet (orta + sağ sütun). Üye olmayana null döner (404).</summary>
    public async Task<ConversationDetailDto?> GetConversationAsync(
        Guid userId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var conversation = await db.Conversations
            .AsNoTracking()
            .Where(c => c.Id == conversationId && (c.BuyerId == userId || c.SellerId == userId))
            .Select(c => new
            {
                c.Id,
                c.BuyerId,
                c.SellerId,
                Listing = new
                {
                    c.Listing!.Id,
                    c.Listing.Title,
                    c.Listing.Slug,
                    c.Listing.Price,
                    c.Listing.Condition,
                    c.Listing.Status,
                    CoverKey = c.Listing.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault()
                }
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (conversation is null)
        {
            return null;
        }

        var messages = await db.Messages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversation.Id)
            .OrderByDescending(m => m.SentAt)
            .Take(MessageWindow)
            .Select(m => new { m.Id, m.SenderId, m.Body, m.SentAt, m.ReadAt, m.Type })
            .ToListAsync(cancellationToken);

        var counterpartId = conversation.BuyerId == userId ? conversation.SellerId : conversation.BuyerId;
        var counterpart = (await accounts.GetUserSummariesAsync([counterpartId], cancellationToken))
            .GetValueOrDefault(counterpartId);

        return new ConversationDetailDto(
            conversation.Id,
            conversation.Listing.Id,
            conversation.Listing.Title,
            conversation.Listing.Slug,
            conversation.Listing.Price,
            conversation.Listing.CoverKey == null
                ? null
                : storage.GetUrl(conversation.Listing.CoverKey, ImageSize.Card),
            conversation.Listing.Condition,
            conversation.Listing.Status,
            counterpartId,
            counterpart?.DisplayName ?? "Kullanıcı",
            counterpart?.Initials ?? "?",
            counterpart?.AvatarUrl,
            counterpart?.LastSeenAt,
            conversation.BuyerId == userId,
            messages
                .OrderBy(m => m.SentAt)
                .Select(m => new ChatMessageDto(
                    m.Id, m.SenderId, m.Body, m.SentAt, m.ReadAt, m.SenderId == userId, m.Type))
                .ToList());
    }

    /// <summary>Hub'ın gruba katılmadan önce sorduğu üyelik kontrolü.</summary>
    public Task<bool> IsMemberAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken = default) =>
        db.Conversations.AnyAsync(
            c => c.Id == conversationId && (c.BuyerId == userId || c.SellerId == userId),
            cancellationToken);

    /// <summary>
    /// İlan detayındaki "Satıcıya mesaj at" (1d → 1h). Aynı ilan + alıcı için tek sohbet:
    /// varsa o açılır, yoksa yenisi kurulur.
    /// </summary>
    public async Task<Result<Guid>> StartConversationAsync(
        Guid buyerId, Guid listingId, CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings
            .AsNoTracking()
            .Where(l => l.Id == listingId && l.Status != ListingStatus.Taslak)
            .Select(l => new { l.Id, l.SellerId })
            .FirstOrDefaultAsync(cancellationToken);

        if (listing is null)
        {
            return Result<Guid>.Failure("İlan bulunamadı.");
        }

        if (listing.SellerId == buyerId)
        {
            return Result<Guid>.Failure("Kendi ilanına mesaj atamazsın.");
        }

        var existing = await db.Conversations
            .Where(c => c.ListingId == listing.Id && c.BuyerId == buyerId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is { } id)
        {
            return Result<Guid>.Success(id);
        }

        var now = DateTime.UtcNow;

        var conversation = new Conversation
        {
            ListingId = listing.Id,
            BuyerId = buyerId,
            SellerId = listing.SellerId,
            CreatedAt = now,
            LastMessageAt = now
        };

        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(conversation.Id);
    }

    /// <summary>
    /// Gövde kuralları burada duruyor: hub MVC model doğrulamasından geçmez, iki giriş
    /// noktası da aynı sınırlara uymalı.
    /// </summary>
    public async Task<Result<ChatMessageDto>> SendAsync(
        Guid senderId, Guid conversationId, string? body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Result<ChatMessageDto>.Failure("Boş mesaj gönderilemez.");
        }

        if (body.Length > MaxBodyLength)
        {
            return Result<ChatMessageDto>.Failure("Mesaj en fazla 2.000 karakter olabilir.");
        }

        var conversation = await db.Conversations
            .FirstOrDefaultAsync(
                c => c.Id == conversationId && (c.BuyerId == senderId || c.SellerId == senderId),
                cancellationToken);

        if (conversation is null)
        {
            return Result<ChatMessageDto>.Failure("Sohbet bulunamadı.");
        }

        var now = DateTime.UtcNow;

        var message = new Message
        {
            ConversationId = conversation.Id,
            SenderId = senderId,
            Body = body.Trim(),
            SentAt = now
        };

        db.Messages.Add(message);
        conversation.LastMessageAt = now;

        await db.SaveChangesAsync(cancellationToken);

        await NotifyRecipientAsync(conversation, senderId, message.Body, cancellationToken);

        return Result<ChatMessageDto>.Success(
            new ChatMessageDto(message.Id, message.SenderId, message.Body, message.SentAt, null, Mine: true));
    }

    /// <summary>
    /// Karşı tarafın ziline bir satır düşer. Sohbet açıkken de yazılır — bildirim
    /// okunmamış kaldığı sürece tazelenir (<c>collapse</c>), sohbete girildiğinde de
    /// okundu sayılır; on mesajlık bir konuşma zilde on satır bırakmaz.
    /// </summary>
    private async Task NotifyRecipientAsync(
        Conversation conversation, Guid senderId, string body, CancellationToken cancellationToken)
    {
        var recipientId = conversation.BuyerId == senderId ? conversation.SellerId : conversation.BuyerId;

        var sender = (await accounts.GetUserSummariesAsync([senderId], cancellationToken))
            .GetValueOrDefault(senderId);

        var listingTitle = await db.Listings
            .Where(l => l.Id == conversation.ListingId)
            .Select(l => l.Title)
            .FirstOrDefaultAsync(cancellationToken);

        await notifications.PushAsync(
            recipientId,
            NotificationKind.YeniMesaj,
            $"{sender?.DisplayName ?? "Bir kullanıcı"} sana mesaj yazdı",
            listingTitle is null ? Preview(body) : $"{listingTitle} · {Preview(body)}",
            $"/mesajlar/{conversation.Id}",
            conversation.ListingId,
            collapse: true,
            cancellationToken);
    }

    /// <summary>Bildirimin ikinci satırı mesajın tamamını taşımaz — ilk cümlesi yeter.</summary>
    private static string Preview(string body) =>
        body.Length <= 90 ? body : body[..89].TrimEnd() + "…";

    /// <summary>
    /// İlanın durumu değişince o ilana bağlı her sohbete bir sistem mesajı düşer — alıcı
    /// satıcıya sormadan öğrensin. Gönderen satıcıdır: değişikliği kendi yaptığı için
    /// ona okunmamış görünmez, alıcıdaysa okunmamış rozeti olarak çıkar.
    /// </summary>
    public async Task<IReadOnlyList<PostedSystemMessage>> AnnounceAsync(
        Guid listingId, string body, CancellationToken cancellationToken = default)
    {
        var conversations = await db.Conversations
            .Where(c => c.ListingId == listingId)
            .ToListAsync(cancellationToken);

        if (conversations.Count == 0)
        {
            return [];
        }

        var now = DateTime.UtcNow;
        var posted = new List<PostedSystemMessage>(conversations.Count);

        foreach (var conversation in conversations)
        {
            var message = new Message
            {
                ConversationId = conversation.Id,
                SenderId = conversation.SellerId,
                Body = body,
                Type = MessageType.Sistem,
                SentAt = now
            };

            db.Messages.Add(message);
            conversation.LastMessageAt = now;

            posted.Add(new PostedSystemMessage(
                conversation.Id,
                new ChatMessageDto(
                    message.Id, message.SenderId, message.Body, now, null, Mine: false, MessageType.Sistem)));
        }

        await db.SaveChangesAsync(cancellationToken);

        // Sistem mesajı satıcının kararını anlatır; öğrenmesi gereken alıcıdır.
        await notifications.PushManyAsync(
            [.. conversations.Select(c => c.BuyerId)],
            NotificationKind.YeniMesaj,
            body,
            "Konuştuğun ilanda bir değişiklik var.",
            "/mesajlar",
            listingId: listingId,
            cancellationToken: cancellationToken);

        return posted;
    }

    /// <summary>Sohbet açılınca karşı tarafın mesajları okundu sayılır; "Görüldü" buradan beslenir.</summary>
    public async Task<int> MarkReadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        if (!await IsMemberAsync(userId, conversationId, cancellationToken))
        {
            return 0;
        }

        var unread = await db.Messages
            .Where(m => m.ConversationId == conversationId && m.SenderId != userId && m.ReadAt == null)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;

        foreach (var message in unread)
        {
            message.ReadAt = now;
        }

        if (unread.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        // Sohbet açıldıysa zildeki satırın işi bitti: kullanıcı mesajı zaten gördü.
        // Okunmamış mesaj olmasa da çalışır — bildirim mesajdan sonra da okunabilir.
        var url = $"/mesajlar/{conversationId}";

        await db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null && n.Url == url)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);

        return unread.Count;
    }
}
