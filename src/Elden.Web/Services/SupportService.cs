using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Destek talepleri — kullanıcı tarafı (/destek). Yönetim tarafı
/// <see cref="ModerationService"/>'te; ikisi aynı tabloyu okur, akış tek yerde durur.
///
/// Talep sohbetten ayrıdır: alıcı-satıcı yazışması ilana bağlıdır ve karşı taraf başka bir
/// kullanıcıdır. Burada karşı taraf yönetimdir, kimliği de Identity kullanıcısı değildir —
/// mesajda gönderen kimliği değil "yönetimden mi geldi" bayrağı taşınır.
/// </summary>
public class SupportService(EldenDbContext db, NotificationService notifications)
{
    /// <summary>Bir kullanıcının aynı anda açık tutabileceği talep sayısı.</summary>
    private const int MaxOpenTickets = 5;

    public async Task<SupportListViewModel> GetMineAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        // Talep numarası kimlikten türetiliyor; biçimleme bellekte yapılır — Guid'i metne
        // çevirip kesmenin SQL karşılığı yok.
        var rows = await db.SupportTickets
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.LastMessageAt)
            .Select(t => new
            {
                t.Id,
                t.Subject,
                t.Topic,
                t.Status,
                t.CreatedAt,
                t.LastMessageAt,
                Unread = t.Messages.Count(m => m.FromAdmin && m.ReadAt == null)
            })
            .ToListAsync(cancellationToken);

        return new SupportListViewModel(
        [
            .. rows.Select(t => new SupportTicketRowDto(
                t.Id, Number(t.Id), t.Subject, t.Topic, t.Status, t.CreatedAt, t.LastMessageAt, t.Unread))
        ]);
    }

    /// <summary>
    /// Tek talep. Açılınca yönetimin yanıtları okundu sayılır — listedeki rozet ve zildeki
    /// bildirim aynı anda düşer.
    /// </summary>
    public async Task<SupportTicketDetailViewModel?> GetAsync(
        Guid userId, Guid ticketId, CancellationToken cancellationToken = default)
    {
        var ticket = await db.SupportTickets
            .Include(t => t.Messages)
            .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId, cancellationToken);

        if (ticket is null)
        {
            return null;
        }

        var unread = ticket.Messages.Where(m => m.FromAdmin && m.ReadAt is null).ToList();

        if (unread.Count > 0)
        {
            var now = DateTime.UtcNow;

            foreach (var message in unread)
            {
                message.ReadAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        var listing = ticket.ListingId is { } listingId
            ? await db.Listings
                .AsNoTracking()
                .Where(l => l.Id == listingId)
                .Select(l => new { l.Title, l.Slug })
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        return new SupportTicketDetailViewModel(
            Row(ticket, 0),
            [.. ticket.Messages
                .OrderBy(m => m.SentAt)
                .Select(m => new TicketMessageDto(m.FromAdmin, m.AuthorName, m.Body, m.SentAt))],
            ticket.ListingId,
            listing?.Title,
            listing?.Slug);
    }

    /// <summary>Yeni talep açar ve ilk mesajı yazar.</summary>
    public async Task<Result<Guid>> OpenAsync(
        Guid userId, TicketFormViewModel form, CancellationToken cancellationToken = default)
    {
        var open = await db.SupportTickets.CountAsync(
            t => t.UserId == userId && t.Status != TicketStatus.Kapali, cancellationToken);

        if (open >= MaxOpenTickets)
        {
            return Result<Guid>.Failure(
                $"Aynı anda en fazla {MaxOpenTickets} açık talebin olabilir. "
                + "Önce mevcut taleplerinden birini kapat.");
        }

        // İlan künyesi yalnızca kullanıcının kendi ilanıysa taşınır: başkasının ilanı için
        // açılan talep şikayet olur, orası ayrı akış.
        var listingId = form.ListingId is { } id
            && await db.Listings.AnyAsync(l => l.Id == id && l.SellerId == userId, cancellationToken)
                ? id
                : null as Guid?;

        var now = DateTime.UtcNow;

        var ticket = new SupportTicket
        {
            UserId = userId,
            Subject = form.Subject!.Trim(),
            Topic = form.Topic,
            ListingId = listingId,
            Status = TicketStatus.Acik,
            CreatedAt = now,
            LastMessageAt = now
        };

        ticket.Messages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id,
            FromAdmin = false,
            Body = form.Body!.Trim(),
            SentAt = now
        });

        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(ticket.Id);
    }

    /// <summary>
    /// Kullanıcının yanıtı. Kapalı talebe yazmak onu yeniden açar — kullanıcıyı aynı
    /// konu için ikinci bir talep açmaya zorlamak, geçmişi ikiye bölmekten başka bir şey
    /// yapmıyor.
    /// </summary>
    public async Task<Result> ReplyAsync(
        Guid userId, Guid ticketId, string? body, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure("Boş mesaj gönderilemez.");
        }

        var ticket = await db.SupportTickets
            .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId, cancellationToken);

        if (ticket is null)
        {
            return Result.Failure("Talep bulunamadı.");
        }

        var now = DateTime.UtcNow;

        db.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id,
            FromAdmin = false,
            Body = body.Trim(),
            SentAt = now
        });

        ticket.Status = TicketStatus.Acik;
        ticket.LastMessageAt = now;
        ticket.ClosedAt = null;

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> CloseAsync(
        Guid userId, Guid ticketId, CancellationToken cancellationToken = default)
    {
        var ticket = await db.SupportTickets
            .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId, cancellationToken);

        if (ticket is null || ticket.Status == TicketStatus.Kapali)
        {
            return Result.Failure("Kapatılacak talep bulunamadı.");
        }

        ticket.Status = TicketStatus.Kapali;
        ticket.ClosedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Yönetimin yanıtı. <see cref="ModerationService"/> buradan çağırır: talebin akışı
    /// ve bildirimi tek yerde kalsın.
    /// </summary>
    public async Task<Result> AnswerAsync(
        Guid ticketId, string body, string adminName, bool close,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure("Boş yanıt gönderilemez.");
        }

        var ticket = await db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
        {
            return Result.Failure("Talep bulunamadı.");
        }

        var now = DateTime.UtcNow;

        db.SupportTicketMessages.Add(new SupportTicketMessage
        {
            TicketId = ticket.Id,
            FromAdmin = true,
            AuthorName = adminName,
            Body = body.Trim(),
            SentAt = now
        });

        ticket.Status = close ? TicketStatus.Kapali : TicketStatus.Yanitlandi;
        ticket.LastMessageAt = now;
        ticket.ClosedAt = close ? now : null;

        await db.SaveChangesAsync(cancellationToken);

        await notifications.PushAsync(
            ticket.UserId,
            NotificationKind.DestekYaniti,
            "Destek talebine yanıt geldi",
            $"“{ticket.Subject}” talebini yanıtladık.",
            $"/destek/{ticket.Id}",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    private static SupportTicketRowDto Row(SupportTicket ticket, int unread) =>
        new(ticket.Id, ticket.Number, ticket.Subject, ticket.Topic, ticket.Status,
            ticket.CreatedAt, ticket.LastMessageAt, unread);

    /// <summary>Okunur talep numarası — varlığın <see cref="SupportTicket.Number"/> ile aynı biçim.</summary>
    public static string Number(Guid ticketId) => "DT-" + ticketId.ToString("N")[..8].ToUpperInvariant();
}
