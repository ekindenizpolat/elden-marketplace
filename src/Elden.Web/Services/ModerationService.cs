using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Yönetim panelinin denetim tarafı: şikayet kuyruğu, destek talepleri, ilan kaldırma ve
/// hesap askısı.
///
/// Üç kural bütün işlemlerde ortak:
/// <list type="number">
///   <item>
///     Kullanıcıya dokunan her karar <b>kullanıcıya söylenir</b> — bildirim yazılmadan
///     hiçbir ilan kaldırılmaz, hiçbir hesap askıya alınmaz. Sebebini bilmeyen kullanıcı
///     ne düzelteceğini de bilemez.
///   </item>
///   <item>
///     Her işlem <see cref="ModerationAction"/> olarak deftere yazılır: kararı kimin,
///     ne zaman ve niçin verdiği sonradan sorulur.
///   </item>
///   <item>
///     Hiçbir şey silinmez. İlan <see cref="ListingStatus.Reddedildi"/> olur, askı
///     kaldırılınca kaydı kalır, şikayet kapanınca kuyrukta durur.
///   </item>
/// </list>
/// </summary>
public class ModerationService(
    EldenDbContext db,
    NotificationService notifications,
    SupportService support,
    BanGuard bans,
    ImageStorage storage)
{
    /// <summary>Listelerin üst sınırı — panel sayfalama istemeyecek kadar küçük.</summary>
    private const int PageSize = 200;

    /// <summary>Kullanıcı ve ilan aramasında dönen satır sayısı.</summary>
    private const int SearchSize = 60;

    // — özet —

    /// <summary>Üst menüdeki rozet ve genel bakıştaki denetim kartları.</summary>
    public async Task<AdminModerationSummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return new AdminModerationSummary(
            await db.Reports.CountAsync(
                r => r.Status == ReportStatus.Acik || r.Status == ReportStatus.Inceleniyor, cancellationToken),
            await db.SupportTickets.CountAsync(t => t.Status == TicketStatus.Acik, cancellationToken),
            await db.UserBans.CountAsync(
                b => b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now), cancellationToken),
            await db.Listings.CountAsync(l => l.Status == ListingStatus.Reddedildi, cancellationToken));
    }

    // — şikayetler —

    public async Task<AdminReportsViewModel> GetReportsAsync(
        ReportStatus? filter = null, CancellationToken cancellationToken = default)
    {
        var query = db.Reports.AsNoTracking();

        if (filter is { } status)
        {
            query = query.Where(r => r.Status == status);
        }

        var rows = await query
            // Açık şikayetler önce; içlerinde en eskisi (en uzun bekleyen) üstte.
            .OrderBy(r => r.Status == ReportStatus.IslemYapildi || r.Status == ReportStatus.Reddedildi)
            .ThenBy(r => r.CreatedAt)
            .Take(PageSize)
            .Select(r => new
            {
                r.Id, r.TargetType, r.Reason, r.Status, r.Description, r.CreatedAt,
                r.ResolvedAt, r.ResolvedBy, r.ResolutionNote, r.ReporterId, r.TargetUserId,
                r.ListingId, r.ListingTitle,
                ListingSlug = r.Listing == null ? null : r.Listing.Slug,
                ListingState = r.Listing == null ? (ListingStatus?)null : r.Listing.Status
            })
            .ToListAsync(cancellationToken);

        var names = await NamesAsync(
            [.. rows.Select(r => r.ReporterId), .. rows.Where(r => r.TargetUserId != null).Select(r => r.TargetUserId!.Value)],
            cancellationToken);

        var banned = await ActiveBanUserIdsAsync(
            [.. rows.Where(r => r.TargetUserId != null).Select(r => r.TargetUserId!.Value)], cancellationToken);

        // Aynı kişi hakkında kaç şikayet var? Tek olay ile tekrar eden desen aynı şey değil.
        var targets = rows.Where(r => r.TargetUserId != null).Select(r => r.TargetUserId!.Value).Distinct().ToList();

        var counts = await db.Reports
            .AsNoTracking()
            .Where(r => r.TargetUserId != null && targets.Contains(r.TargetUserId.Value))
            .GroupBy(r => r.TargetUserId!.Value)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.UserId, g => g.Count, cancellationToken);

        var reports = rows
            .Select(r => new AdminReportRow(
                r.Id, r.TargetType, r.Reason, r.Status, r.Description, r.CreatedAt,
                r.ResolvedAt, r.ResolvedBy, r.ResolutionNote,
                r.ReporterId, names.GetValueOrDefault(r.ReporterId, "Kullanıcı"),
                r.TargetUserId,
                r.TargetUserId is { } target ? names.GetValueOrDefault(target, "Kullanıcı") : null,
                r.TargetUserId is { } id && banned.Contains(id),
                r.ListingId, r.ListingTitle, r.ListingSlug, r.ListingState,
                r.TargetUserId is { } key ? counts.GetValueOrDefault(key) : 0))
            .ToList();

        var open = await db.Reports.CountAsync(
            r => r.Status == ReportStatus.Acik || r.Status == ReportStatus.Inceleniyor, cancellationToken);

        return new AdminReportsViewModel(
            reports, filter, open, await db.Reports.CountAsync(cancellationToken));
    }

    /// <summary>
    /// Şikayeti sonuçlandırır. Şikayetçiye kararın kendisi bildirilir; ne yapıldığı
    /// (ilan kaldırıldı mı, hesap askıya alındı mı) söylenmez — o bilgi hedefin kaydıdır.
    /// </summary>
    public async Task<Result> ResolveReportAsync(
        Guid reportId,
        ReportStatus status,
        string? note,
        string admin,
        CancellationToken cancellationToken = default)
    {
        if (status is not (ReportStatus.Inceleniyor or ReportStatus.IslemYapildi or ReportStatus.Reddedildi))
        {
            return Result.Failure("Geçersiz karar.");
        }

        var report = await db.Reports.FirstOrDefaultAsync(r => r.Id == reportId, cancellationToken);

        if (report is null)
        {
            return Result.Failure("Şikayet bulunamadı.");
        }

        var closing = status is ReportStatus.IslemYapildi or ReportStatus.Reddedildi;

        report.Status = status;
        report.ResolutionNote = Trimmed(note);
        report.ResolvedBy = admin;
        report.ResolvedAt = closing ? DateTime.UtcNow : null;

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.SikayetSonuclandi,
            Admin = admin,
            ListingId = report.ListingId,
            UserId = report.TargetUserId,
            Note = $"{Formatting.Turkish.ReportState(status)}. {Trimmed(note)}".Trim()
        });

        await db.SaveChangesAsync(cancellationToken);

        // "İnceleniyor" bir karar değil, kuyruk hâli — şikayetçiyi her adımda rahatsız etmeyiz.
        if (closing)
        {
            await notifications.PushAsync(
                report.ReporterId,
                NotificationKind.SikayetSonucu,
                status == ReportStatus.IslemYapildi
                    ? "Şikayetin incelendi ve işlem yapıldı"
                    : "Şikayetin incelendi",
                Trimmed(note) ?? (status == ReportStatus.IslemYapildi
                    ? "Bildirdiğin durum için gerekli adımları attık. Teşekkürler."
                    : "İncelememizde kurallara aykırı bir durum bulamadık."),
                cancellationToken: cancellationToken);
        }

        return Result.Success();
    }

    // — destek talepleri —

    public async Task<AdminTicketsViewModel> GetTicketsAsync(
        TicketStatus? filter = null, CancellationToken cancellationToken = default)
    {
        var query = db.SupportTickets.AsNoTracking();

        if (filter is { } status)
        {
            query = query.Where(t => t.Status == status);
        }

        var rows = await query
            // Yanıt bekleyenler önce; içlerinde en uzun bekleyen üstte.
            .OrderBy(t => t.Status == TicketStatus.Kapali)
            .ThenBy(t => t.Status == TicketStatus.Yanitlandi)
            .ThenBy(t => t.LastMessageAt)
            .Take(PageSize)
            .Select(t => new
            {
                t.Id, t.Subject, t.Topic, t.Status, t.UserId, t.CreatedAt, t.LastMessageAt,
                Count = t.Messages.Count
            })
            .ToListAsync(cancellationToken);

        var names = await NamesAsync([.. rows.Select(r => r.UserId)], cancellationToken);

        var tickets = rows
            .Select(t => new AdminTicketRow(
                t.Id, SupportService.Number(t.Id), t.Subject, t.Topic, t.Status,
                t.UserId, names.GetValueOrDefault(t.UserId, "Kullanıcı"),
                t.CreatedAt, t.LastMessageAt, t.Count, t.Status == TicketStatus.Acik))
            .ToList();

        return new AdminTicketsViewModel(
            tickets,
            filter,
            await db.SupportTickets.CountAsync(t => t.Status == TicketStatus.Acik, cancellationToken));
    }

    public async Task<AdminTicketDetailViewModel?> GetTicketAsync(
        Guid ticketId, CancellationToken cancellationToken = default)
    {
        var ticket = await db.SupportTickets
            .AsNoTracking()
            .Include(t => t.Messages)
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
        {
            return null;
        }

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == ticket.UserId)
            .Select(u => new { u.DisplayName, u.UserName, u.Email })
            .FirstOrDefaultAsync(cancellationToken);

        var listingTitle = ticket.ListingId is { } listingId
            ? await db.Listings.Where(l => l.Id == listingId).Select(l => l.Title)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var banned = await ActiveBanUserIdsAsync([ticket.UserId], cancellationToken);

        return new AdminTicketDetailViewModel(
            new AdminTicketRow(
                ticket.Id, ticket.Number, ticket.Subject, ticket.Topic, ticket.Status,
                ticket.UserId, user?.DisplayName ?? user?.UserName ?? "Kullanıcı",
                ticket.CreatedAt, ticket.LastMessageAt, ticket.Messages.Count,
                ticket.Status == TicketStatus.Acik),
            [.. ticket.Messages
                .OrderBy(m => m.SentAt)
                .Select(m => new TicketMessageDto(m.FromAdmin, m.AuthorName, m.Body, m.SentAt))],
            user?.Email,
            banned.Contains(ticket.UserId),
            ticket.ListingId,
            listingTitle);
    }

    /// <summary>Yanıtı yazar (akış <see cref="SupportService"/>'te) ve deftere işler.</summary>
    public async Task<Result> AnswerTicketAsync(
        Guid ticketId, string body, bool close, string admin, CancellationToken cancellationToken = default)
    {
        var answered = await support.AnswerAsync(ticketId, body, admin, close, cancellationToken);

        if (!answered.Succeeded)
        {
            return answered;
        }

        var userId = await db.SupportTickets
            .Where(t => t.Id == ticketId)
            .Select(t => (Guid?)t.UserId)
            .FirstOrDefaultAsync(cancellationToken);

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.DestekYaniti,
            Admin = admin,
            UserId = userId,
            Note = Preview(body)
        });

        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // — ilanlar —

    public async Task<AdminListingsViewModel> GetListingsAsync(
        string? query = null,
        ListingStatus? status = null,
        bool onlyReported = false,
        CancellationToken cancellationToken = default)
    {
        var listings = db.Listings.AsNoTracking().Where(l => l.Status != ListingStatus.Taslak);

        if (status is { } state)
        {
            listings = listings.Where(l => l.Status == state);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();

            // İlan numarası aramanın en kesin hâli: şikayette, destek talebinde ve satıcıyla
            // yazışmada numara konuşuluyor. Numara tanındığında başlıkta ayrıca aranmaz —
            // 32 haneli bir metin zaten hiçbir başlıkta geçmez, sonuç boş çıkardı.
            listings = Listing.TryParseNumber(term, out var listingId)
                ? listings.Where(l => l.Id == listingId)
                : listings.Where(l => l.Title.Contains(term) || l.City.Contains(term));
        }

        if (onlyReported)
        {
            listings = listings.Where(l => db.Reports.Any(r => r.ListingId == l.Id));
        }

        var rows = await listings
            .OrderByDescending(l => l.CreatedAt)
            .Take(SearchSize)
            .Select(l => new
            {
                l.Id, l.Title, l.Slug, l.Price, l.Status, l.CreatedAt, l.SellerId, l.ModerationNote,
                CategoryName = l.Category == null ? null : l.Category.Name,
                CoverKey = l.Photos.OrderBy(p => p.Order).Select(p => p.StorageKey).FirstOrDefault(),
                ReportCount = db.Reports.Count(r => r.ListingId == l.Id)
            })
            .ToListAsync(cancellationToken);

        var names = await NamesAsync([.. rows.Select(r => r.SellerId)], cancellationToken);

        return new AdminListingsViewModel(
            [.. rows.Select(l => new AdminListingRow(
                l.Id, l.Title, l.Slug, l.Price, l.Status, l.CreatedAt, l.SellerId,
                names.GetValueOrDefault(l.SellerId, "Kullanıcı"), l.CategoryName, l.ReportCount,
                l.ModerationNote,
                l.CoverKey == null ? null : storage.GetUrl(l.CoverKey, ImageSize.Thumb)))],
            query,
            status,
            await db.Listings.CountAsync(
                l => db.Reports.Any(r => r.ListingId == l.Id) && l.Status != ListingStatus.Reddedildi,
                cancellationToken));
    }

    /// <summary>
    /// İlanı yayından kaldırır. Gerekçe zorunlu değil ama şiddetle beklenir: ilanın
    /// üstünde de (<see cref="Listing.ModerationNote"/>) bildirimde de o metin görünür.
    /// </summary>
    public async Task<Result> TakeDownListingAsync(
        Guid listingId, string? note, string admin, CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.Id == listingId, cancellationToken);

        if (listing is null)
        {
            return Result.Failure("İlan bulunamadı.");
        }

        if (listing.Status == ListingStatus.Reddedildi)
        {
            return Result.Failure("İlan zaten yayından kaldırılmış.");
        }

        var now = DateTime.UtcNow;
        var reason = Trimmed(note);

        listing.Status = ListingStatus.Reddedildi;
        listing.ModerationNote = reason;
        listing.ModeratedAt = now;
        listing.UpdatedAt = now;

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.IlanKaldirildi,
            Admin = admin,
            ListingId = listing.Id,
            UserId = listing.SellerId,
            Note = reason
        });

        await db.SaveChangesAsync(cancellationToken);

        await notifications.PushAsync(
            listing.SellerId,
            NotificationKind.IlanReddedildi,
            "İlanın yayından kaldırıldı",
            reason is null
                ? $"“{listing.Title}” kurallara aykırı bulundu ve yayından kaldırıldı."
                : $"“{listing.Title}” yayından kaldırıldı. Gerekçe: {reason}",
            "/ilanlarim?durum=reddedildi",
            listing.Id,
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    /// <summary>Kaldırma kararını geri alır; ilan süresi dolmuş olarak döner, yayına satıcı çıkarır.</summary>
    public async Task<Result> RestoreListingAsync(
        Guid listingId, string? note, string admin, CancellationToken cancellationToken = default)
    {
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.Id == listingId, cancellationToken);

        if (listing is null || listing.Status != ListingStatus.Reddedildi)
        {
            return Result.Failure("Geri alınacak bir kaldırma kararı yok.");
        }

        var now = DateTime.UtcNow;

        // Doğrudan yayına alınmaz: ilan kaldırıldığından beri kota değişmiş olabilir ve
        // yayına döndürme kotayı denetleyen tek yerden (İlanlarım → tekrar yayınla) geçmeli.
        listing.Status = ListingStatus.SuresiDoldu;
        listing.ExpiresAt = now;
        listing.ModerationNote = null;
        listing.ModeratedAt = now;
        listing.UpdatedAt = now;

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.IlanGeriAlindi,
            Admin = admin,
            ListingId = listing.Id,
            UserId = listing.SellerId,
            Note = Trimmed(note)
        });

        await db.SaveChangesAsync(cancellationToken);

        await notifications.PushAsync(
            listing.SellerId,
            NotificationKind.IlanGeriYayinda,
            "İlanın hakkındaki karar geri alındı",
            $"“{listing.Title}” tekrar senin. İlanlarım ekranından yayına alabilirsin.",
            "/ilanlarim?durum=suresi-doldu",
            listing.Id,
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    // — kullanıcılar —

    public async Task<AdminUsersViewModel> GetUsersAsync(
        string? query = null, string? filter = null, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var users = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();

            users = users.Where(u =>
                (u.DisplayName != null && u.DisplayName.Contains(term))
                || (u.UserName != null && u.UserName.Contains(term))
                || (u.Email != null && u.Email.Contains(term))
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        if (filter == "askida")
        {
            users = users.Where(u => db.UserBans.Any(b =>
                b.UserId == u.Id && b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now)));
        }
        else if (filter == "sikayetli")
        {
            users = users.Where(u => db.Reports.Any(r => r.TargetUserId == u.Id));
        }

        var rows = await users
            .OrderByDescending(u => u.CreatedAt)
            .Take(SearchSize)
            .Select(u => new AdminUserRow(
                u.Id,
                u.DisplayName ?? u.UserName ?? "Kullanıcı",
                u.Email,
                u.PhoneNumber,
                u.CreatedAt,
                db.Listings.Count(l => l.SellerId == u.Id && l.Status != ListingStatus.Taslak),
                db.Reports.Count(r => r.TargetUserId == u.Id),
                db.UserBans.Any(b => b.UserId == u.Id && b.LiftedAt == null
                                     && (b.ExpiresAt == null || b.ExpiresAt > now)),
                db.UserBans
                    .Where(b => b.UserId == u.Id && b.LiftedAt == null
                                && (b.ExpiresAt == null || b.ExpiresAt > now))
                    .Select(b => b.ExpiresAt)
                    .FirstOrDefault(),
                db.UserBans
                    .Where(b => b.UserId == u.Id && b.LiftedAt == null
                                && (b.ExpiresAt == null || b.ExpiresAt > now))
                    .Select(b => b.Reason)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);

        var bannedCount = await db.UserBans.CountAsync(
            b => b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now), cancellationToken);

        return new AdminUsersViewModel(rows, query, filter, bannedCount);
    }

    /// <summary>
    /// Tek kullanıcının dosyası: ilanları, hakkındaki şikayetler, askı geçmişi, destek
    /// talepleri ve hesabına dokunan işlemler. Karar bunların hepsine bakmadan verilmez.
    /// </summary>
    public async Task<AdminUserDetailViewModel?> GetUserAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id, u.DisplayName, u.UserName, u.Email, u.PhoneNumber, u.CreatedAt,
                u.Bio, u.City, u.District
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        var bans = await db.UserBans
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BannedAt)
            .Select(b => new AdminBanRow(
                b.Id, b.Reason, b.InternalNote, b.BannedAt, b.ExpiresAt, b.BannedBy,
                b.LiftedAt, b.LiftedBy,
                b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now)))
            .ToListAsync(cancellationToken);

        var active = bans.FirstOrDefault(b => b.Active);

        var listings = await db.Listings
            .AsNoTracking()
            .Where(l => l.SellerId == userId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(PageSize)
            .Select(l => new AdminUserListingRow(
                l.Id, l.Title, l.Slug, l.Price, l.Status, l.CreatedAt, l.ViewCount, l.ModerationNote))
            .ToListAsync(cancellationToken);

        var reports = await db.Reports
            .AsNoTracking()
            .Where(r => r.TargetUserId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id, r.TargetType, r.Reason, r.Status, r.Description, r.CreatedAt,
                r.ResolvedAt, r.ResolvedBy, r.ResolutionNote, r.ReporterId,
                r.ListingId, r.ListingTitle
            })
            .ToListAsync(cancellationToken);

        var reporterNames = await NamesAsync([.. reports.Select(r => r.ReporterId)], cancellationToken);
        var displayName = user.DisplayName ?? user.UserName ?? "Kullanıcı";

        var tickets = await db.SupportTickets
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderByDescending(t => t.LastMessageAt)
            .Select(t => new
            {
                t.Id, t.Subject, t.Topic, t.Status, t.CreatedAt, t.LastMessageAt,
                Count = t.Messages.Count
            })
            .ToListAsync(cancellationToken);

        var actions = await db.ModerationActions
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .Select(a => new
            {
                a.Kind, a.Admin, a.Note, a.CreatedAt, a.ListingId,
                ListingTitle = db.Listings.Where(l => l.Id == a.ListingId).Select(l => l.Title).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return new AdminUserDetailViewModel(
            new AdminUserRow(
                user.Id, displayName, user.Email, user.PhoneNumber, user.CreatedAt,
                listings.Count(l => l.Status != ListingStatus.Taslak), reports.Count,
                active is not null, active?.ExpiresAt, active?.Reason),
            user.Bio,
            user.City,
            user.District,
            listings,
            [.. reports.Select(r => new AdminReportRow(
                r.Id, r.TargetType, r.Reason, r.Status, r.Description, r.CreatedAt,
                r.ResolvedAt, r.ResolvedBy, r.ResolutionNote,
                r.ReporterId, reporterNames.GetValueOrDefault(r.ReporterId, "Kullanıcı"),
                userId, displayName, active is not null,
                r.ListingId, r.ListingTitle, null, null, reports.Count))],
            bans,
            [.. tickets.Select(t => new AdminTicketRow(
                t.Id, SupportService.Number(t.Id), t.Subject, t.Topic, t.Status,
                userId, displayName, t.CreatedAt, t.LastMessageAt, t.Count,
                t.Status == TicketStatus.Acik))],
            [.. actions.Select(a => new AdminActionRow(
                a.Kind, a.Admin, a.Note, a.CreatedAt, userId, displayName, a.ListingId, a.ListingTitle))]);
    }

    /// <summary>
    /// Hesabı askıya alır. Süre gün olarak verilir; boş bırakılırsa askı süresizdir.
    ///
    /// İlanlar yayından <b>kaldırılmaz</b>: askı hesabın kendisiyle ilgilidir, ilanların
    /// tek tek değerlendirilmesi ayrı bir karardır. Aykırı ilan varsa o ayrıca kaldırılır.
    /// </summary>
    public async Task<Result> BanAsync(
        Guid userId,
        string reason,
        int? days,
        string? internalNote,
        string admin,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure("Sebep yazmadan hesap askıya alınmaz.");
        }

        if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return Result.Failure("Kullanıcı bulunamadı.");
        }

        var now = DateTime.UtcNow;

        // Yürürlükteki askı varsa yenisi eklenmez, süresi değiştirilir: iki ayrı askı
        // kaydından hangisinin geçerli olduğu sorusu ilk gün sorulur.
        var current = await db.UserBans.FirstOrDefaultAsync(
            b => b.UserId == userId && b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now),
            cancellationToken);

        var expiresAt = days is > 0 ? now.AddDays(days.Value) : null as DateTime?;

        if (current is null)
        {
            db.UserBans.Add(new UserBan
            {
                UserId = userId,
                Reason = reason.Trim(),
                InternalNote = Trimmed(internalNote),
                BannedAt = now,
                ExpiresAt = expiresAt,
                BannedBy = admin
            });
        }
        else
        {
            current.Reason = reason.Trim();
            current.InternalNote = Trimmed(internalNote);
            current.ExpiresAt = expiresAt;
            current.BannedBy = admin;
        }

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.KullaniciAskiyaAlindi,
            Admin = admin,
            UserId = userId,
            Note = expiresAt is null
                ? $"Süresiz. {reason.Trim()}"
                : $"{days} gün. {reason.Trim()}"
        });

        await db.SaveChangesAsync(cancellationToken);

        // Karar bir sonraki isteğe yetişsin: önbellekteki "askı yok" cevabı düşürülür.
        bans.Forget(userId);

        await notifications.PushAsync(
            userId,
            NotificationKind.HesapAskida,
            expiresAt is null ? "Hesabın süresiz askıya alındı" : "Hesabın askıya alındı",
            expiresAt is null
                ? $"Gerekçe: {reason.Trim()}"
                : $"Gerekçe: {reason.Trim()} Askı {expiresAt:d MMMM yyyy} tarihinde kalkacak.",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    /// <summary>Askıyı kaldırır. Kayıt silinmez — geçmiş, ikinci kararın dayanağıdır.</summary>
    public async Task<Result> LiftBanAsync(
        Guid userId, string admin, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var ban = await db.UserBans.FirstOrDefaultAsync(
            b => b.UserId == userId && b.LiftedAt == null && (b.ExpiresAt == null || b.ExpiresAt > now),
            cancellationToken);

        if (ban is null)
        {
            return Result.Failure("Yürürlükte bir askı yok.");
        }

        ban.LiftedAt = now;
        ban.LiftedBy = admin;

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.AskiKaldirildi,
            Admin = admin,
            UserId = userId
        });

        await db.SaveChangesAsync(cancellationToken);

        bans.Forget(userId);

        await notifications.PushAsync(
            userId,
            NotificationKind.HesapAcildi,
            "Hesabının askısı kaldırıldı",
            "Hesabını yeniden kullanabilirsin.",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    // — doğrudan mesaj —

    /// <summary>
    /// Yönetimin kullanıcıya yazdığı serbest mesaj. Sohbet açılmaz: yönetim bir kullanıcı
    /// değil, karşılıklı yazışma isteyen kullanıcı destek talebi açar.
    /// </summary>
    public async Task<Result> MessageUserAsync(
        Guid userId, string title, string body, string admin, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure("Başlık ve mesaj gerekli.");
        }

        if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return Result.Failure("Kullanıcı bulunamadı.");
        }

        db.ModerationActions.Add(new ModerationAction
        {
            Kind = ModerationActionKind.KullaniciyaMesaj,
            Admin = admin,
            UserId = userId,
            Note = Preview(body)
        });

        await db.SaveChangesAsync(cancellationToken);

        await notifications.PushAsync(
            userId,
            NotificationKind.YonetimMesaji,
            title.Trim(),
            body.Trim(),
            "/destek",
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    // — işlem defteri —

    public async Task<IReadOnlyList<AdminActionRow>> GetActionsAsync(
        int take = 60, CancellationToken cancellationToken = default)
    {
        var rows = await db.ModerationActions
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(take)
            .Select(a => new
            {
                a.Kind, a.Admin, a.Note, a.CreatedAt, a.UserId, a.ListingId,
                ListingTitle = db.Listings.Where(l => l.Id == a.ListingId).Select(l => l.Title).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var names = await NamesAsync(
            [.. rows.Where(a => a.UserId != null).Select(a => a.UserId!.Value)], cancellationToken);

        return
        [
            .. rows.Select(a => new AdminActionRow(
                a.Kind, a.Admin, a.Note, a.CreatedAt, a.UserId,
                a.UserId is { } id ? names.GetValueOrDefault(id, "Kullanıcı") : null,
                a.ListingId, a.ListingTitle))
        ];
    }

    // — iç yardımcılar —

    /// <summary>Kimlik → görünen ad. Satır başına sorgu atmamak için toplu okunur.</summary>
    private async Task<Dictionary<Guid, string>> NamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var ids = userIds.Distinct().ToList();

        return await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(
                u => u.Id, u => u.DisplayName ?? u.UserName ?? "Kullanıcı", cancellationToken);
    }

    private async Task<HashSet<Guid>> ActiveBanUserIdsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var now = DateTime.UtcNow;
        var ids = userIds.Distinct().ToList();

        var banned = await db.UserBans
            .AsNoTracking()
            .Where(b => ids.Contains(b.UserId)
                        && b.LiftedAt == null
                        && (b.ExpiresAt == null || b.ExpiresAt > now))
            .Select(b => b.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return [.. banned];
    }

    private static string? Trimmed(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Defterdeki not, mesajın tamamını değil ilk cümlesini taşır.</summary>
    private static string Preview(string body) =>
        body.Length <= 200 ? body.Trim() : body.Trim()[..199] + "…";
}
