using System.ComponentModel.DataAnnotations;
using Elden.Web.Models;

namespace Elden.Web.ViewModels;

// — kullanıcı tarafı: şikayet —

/// <summary>
/// "Şikayet et" formu (ilan detayı ve satıcı profili). Hedef gizli alanda taşınır; hangi
/// ilanın şikayet edildiği kullanıcının seçtiği bir şey değil, bulunduğu sayfadır.
/// </summary>
public class ReportFormViewModel
{
    public ReportTargetType TargetType { get; set; }

    public Guid? ListingId { get; set; }

    public Guid? TargetUserId { get; set; }

    [Required(ErrorMessage = "Bir sebep seç.")]
    public ReportReason? Reason { get; set; }

    [StringLength(2000, ErrorMessage = "Açıklama en fazla 2.000 karakter olabilir.")]
    public string? Description { get; set; }

    /// <summary>Gönderdikten sonra kullanıcı geldiği sayfaya döner.</summary>
    public string? ReturnUrl { get; set; }
}

// — kullanıcı tarafı: destek —

public class TicketFormViewModel
{
    [Required(ErrorMessage = "Konu başlığı yaz.")]
    [StringLength(140, ErrorMessage = "Başlık en fazla 140 karakter olabilir.")]
    public string? Subject { get; set; }

    public TicketTopic Topic { get; set; }

    [Required(ErrorMessage = "Ne olduğunu birkaç cümleyle anlat.")]
    [StringLength(4000, ErrorMessage = "Mesaj en fazla 4.000 karakter olabilir.")]
    public string? Body { get; set; }

    /// <summary>Talep bir ilanla ilgiliyse künyesi — "Karara itiraz et" bunu doldurur.</summary>
    public Guid? ListingId { get; set; }
}

public class TicketReplyFormViewModel
{
    public Guid TicketId { get; set; }

    [Required(ErrorMessage = "Bir şeyler yaz.")]
    [StringLength(4000, ErrorMessage = "Mesaj en fazla 4.000 karakter olabilir.")]
    public string? Body { get; set; }
}

/// <summary>Talep akışındaki tek mesaj — iki taraf da aynı biçimi kullanır.</summary>
public record TicketMessageDto(bool FromAdmin, string? AuthorName, string Body, DateTime SentAt);

public record SupportTicketRowDto(
    Guid Id,
    string Number,
    string Subject,
    TicketTopic Topic,
    TicketStatus Status,
    DateTime CreatedAt,
    DateTime LastMessageAt,
    /// <summary>Kullanıcının henüz okumadığı yanıt sayısı — listedeki rozet.</summary>
    int UnreadReplies);

public record SupportListViewModel(IReadOnlyList<SupportTicketRowDto> Tickets)
{
    public int OpenCount => Tickets.Count(t => t.Status != TicketStatus.Kapali);
}

public record SupportTicketDetailViewModel(
    SupportTicketRowDto Ticket,
    IReadOnlyList<TicketMessageDto> Messages,
    Guid? ListingId,
    string? ListingTitle,
    string? ListingSlug);

/// <summary>Askıya alınmış kullanıcının gördüğü ekran (/engellendi).</summary>
public record BannedViewModel(string Reason, DateTime BannedAt, DateTime? ExpiresAt)
{
    public bool IsPermanent => ExpiresAt is null;
}

// — yönetim tarafı: şikayet kuyruğu —

public record AdminReportRow(
    Guid Id,
    ReportTargetType TargetType,
    ReportReason Reason,
    ReportStatus Status,
    string? Description,
    DateTime CreatedAt,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? ResolutionNote,
    Guid ReporterId,
    string ReporterName,
    Guid? TargetUserId,
    string? TargetUserName,
    bool TargetBanned,
    Guid? ListingId,
    string? ListingTitle,
    string? ListingSlug,
    ListingStatus? ListingState,
    /// <summary>Aynı kişi hakkındaki toplam şikayet sayısı — tek olayla desen aynı şey değil.</summary>
    int ReportsAboutTarget)
{
    public bool IsOpen => Status is ReportStatus.Acik or ReportStatus.Inceleniyor;
}

public record AdminReportsViewModel(
    IReadOnlyList<AdminReportRow> Reports,
    ReportStatus? Filter,
    int OpenCount,
    int TotalCount);

// — yönetim tarafı: destek —

public record AdminTicketRow(
    Guid Id,
    string Number,
    string Subject,
    TicketTopic Topic,
    TicketStatus Status,
    Guid UserId,
    string UserName,
    DateTime CreatedAt,
    DateTime LastMessageAt,
    int MessageCount,
    /// <summary>Sıradaki hamle yönetimde mi? Kuyruğun sıralaması buna bakar.</summary>
    bool WaitingOnAdmin);

public record AdminTicketsViewModel(
    IReadOnlyList<AdminTicketRow> Tickets,
    TicketStatus? Filter,
    int OpenCount);

public record AdminTicketDetailViewModel(
    AdminTicketRow Ticket,
    IReadOnlyList<TicketMessageDto> Messages,
    string? UserEmail,
    bool UserBanned,
    Guid? ListingId,
    string? ListingTitle);

// — yönetim tarafı: kullanıcılar —

public record AdminUserRow(
    Guid Id,
    string DisplayName,
    string? Email,
    string? Phone,
    DateTime CreatedAt,
    int ListingCount,
    int ReportCount,
    bool Banned,
    DateTime? BanExpiresAt,
    string? BanReason = null)
{
    public bool BanIsPermanent => Banned && BanExpiresAt is null;
}

public record AdminUsersViewModel(
    IReadOnlyList<AdminUserRow> Users,
    string? Query,
    string? Filter,
    int BannedCount);

public record AdminBanRow(
    Guid Id,
    string Reason,
    string? InternalNote,
    DateTime BannedAt,
    DateTime? ExpiresAt,
    string BannedBy,
    DateTime? LiftedAt,
    string? LiftedBy,
    bool Active);

public record AdminUserListingRow(
    Guid Id,
    string Title,
    string Slug,
    decimal Price,
    ListingStatus Status,
    DateTime CreatedAt,
    int ViewCount,
    string? ModerationNote);

public record AdminUserDetailViewModel(
    AdminUserRow User,
    string? Bio,
    string? City,
    string? District,
    IReadOnlyList<AdminUserListingRow> Listings,
    IReadOnlyList<AdminReportRow> ReportsAbout,
    IReadOnlyList<AdminBanRow> Bans,
    IReadOnlyList<AdminTicketRow> Tickets,
    IReadOnlyList<AdminActionRow> Actions);

// — yönetim tarafı: ilanlar —

public record AdminListingRow(
    Guid Id,
    string Title,
    string Slug,
    decimal Price,
    ListingStatus Status,
    DateTime CreatedAt,
    Guid SellerId,
    string SellerName,
    string? CategoryName,
    int ReportCount,
    string? ModerationNote,
    string? CoverUrl)
{
    /// <summary>Satıcıyla ve şikayetçiyle aynı numara konuşulsun: künye kimlikten türetilir.</summary>
    public string Number => $"PZ-{Id:N}".ToUpperInvariant();
}

public record AdminListingsViewModel(
    IReadOnlyList<AdminListingRow> Listings,
    string? Query,
    ListingStatus? Status,
    int ReportedCount);

// — yönetim tarafı: işlem defteri —

public record AdminActionRow(
    ModerationActionKind Kind,
    string Admin,
    string? Note,
    DateTime CreatedAt,
    Guid? UserId,
    string? UserName,
    Guid? ListingId,
    string? ListingTitle);

/// <summary>Genel bakıştaki denetim özeti ve üst menüdeki sayaçlar.</summary>
public record AdminModerationSummary(
    int OpenReports,
    int OpenTickets,
    int ActiveBans,
    int TakenDownListings)
{
    public static readonly AdminModerationSummary Empty = new(0, 0, 0, 0);

    /// <summary>Yöneticinin bakması gereken toplam iş — menüdeki tek rozet.</summary>
    public int Pending => OpenReports + OpenTickets;
}

// — yönetim tarafı: formlar —

public class AdminBanFormViewModel
{
    public Guid UserId { get; set; }

    [Required(ErrorMessage = "Sebep yaz — kullanıcı bunu görecek.")]
    [StringLength(500)]
    public string Reason { get; set; } = "";

    /// <summary>Kaç gün süreceği. Boş ya da 0 ise süresiz.</summary>
    [Range(0, 3650, ErrorMessage = "Süre 0 ile 3650 gün arasında olmalı.")]
    public int? Days { get; set; }

    [StringLength(1000)]
    public string? InternalNote { get; set; }
}

public class AdminMessageFormViewModel
{
    public Guid UserId { get; set; }

    [Required(ErrorMessage = "Bir başlık yaz.")]
    [StringLength(160)]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "Mesajı yaz.")]
    [StringLength(600)]
    public string Body { get; set; } = "";
}

public class AdminListingActionFormViewModel
{
    public Guid ListingId { get; set; }

    /// <summary>Kaldırma gerekçesi — satıcıya bildirimde ve ilanlarım ekranında gösterilir.</summary>
    [StringLength(1000)]
    public string? Note { get; set; }
}

public class AdminReportDecisionFormViewModel
{
    public Guid ReportId { get; set; }

    public ReportStatus Status { get; set; }

    [StringLength(1000)]
    public string? Note { get; set; }
}

public class AdminTicketReplyFormViewModel
{
    public Guid TicketId { get; set; }

    [Required(ErrorMessage = "Yanıtı yaz.")]
    [StringLength(4000)]
    public string Body { get; set; } = "";

    /// <summary>İşaretliyse yanıtla birlikte talep kapatılır.</summary>
    public bool Close { get; set; }
}
