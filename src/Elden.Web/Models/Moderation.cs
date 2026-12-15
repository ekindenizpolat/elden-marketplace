namespace Elden.Web.Models;

// — şikayet —

/// <summary>Şikayetin neyi hedeflediği. İkisi bir arada olmaz.</summary>
public enum ReportTargetType
{
    Ilan = 0,
    Kullanici = 1
}

/// <summary>
/// Şikayet sebebi. Serbest metin ayrıca alınır; liste yalnızca kuyruğu sıralamak ve
/// aynı konudaki şikayetleri bir arada görmek için.
/// </summary>
public enum ReportReason
{
    Dolandiricilik = 0,
    YanlisBilgi = 1,
    UygunsuzIcerik = 2,
    Spam = 3,
    YasakliUrun = 4,
    Taciz = 5,
    Diger = 6
}

public enum ReportStatus
{
    /// <summary>Kuyrukta, kimse bakmadı.</summary>
    Acik = 0,

    /// <summary>Bir yönetici üstlendi.</summary>
    Inceleniyor = 1,

    /// <summary>Haklı bulundu, işlem yapıldı.</summary>
    IslemYapildi = 2,

    /// <summary>Haksız bulundu.</summary>
    Reddedildi = 3
}

/// <summary>
/// Kullanıcının bir ilan ya da başka bir kullanıcı hakkındaki şikayeti.
///
/// Şikayet kapandığında <b>silinmez</b>: aynı kullanıcı hakkında tekrar şikayet gelirse
/// yönetici geçmişi görmeden karar veremez. Aynı sebeple hedefin kimliği kayda yazılır,
/// ilan silinse bile şikayet kuyrukta kalır (<see cref="ListingTitle"/>).
/// </summary>
public class Report : Entity
{
    public Guid ReporterId { get; set; }

    public ReportTargetType TargetType { get; set; }

    /// <summary>İlan şikayetinde dolu.</summary>
    public Guid? ListingId { get; set; }
    public Listing? Listing { get; set; }

    /// <summary>
    /// Şikayet anındaki ilan başlığı. İlan silinince bağ kopar ama kuyruktaki satır
    /// "hangi ilandı" sorusunu yine cevaplayabilmeli.
    /// </summary>
    public string? ListingTitle { get; set; }

    /// <summary>Kullanıcı şikayetinde dolu; ilan şikayetinde de ilan sahibiyle doldurulur.</summary>
    public Guid? TargetUserId { get; set; }

    public ReportReason Reason { get; set; }

    /// <summary>Şikayetçinin kendi anlatımı.</summary>
    public string? Description { get; set; }

    public ReportStatus Status { get; set; } = ReportStatus.Acik;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAt { get; set; }

    /// <summary>Kararı veren yönetici adı — admin oturumu Identity kullanıcısı değil, metin taşınır.</summary>
    public string? ResolvedBy { get; set; }

    /// <summary>Şikayetçiye bildirimde gösterilen karar açıklaması.</summary>
    public string? ResolutionNote { get; set; }

    public bool IsOpen => Status is ReportStatus.Acik or ReportStatus.Inceleniyor;
}

// — destek talebi —

public enum TicketTopic
{
    Hesap = 0,
    Ilan = 1,
    Odeme = 2,
    Guvenlik = 3,
    Diger = 4
}

public enum TicketStatus
{
    /// <summary>Kullanıcı yazdı, yönetim henüz cevaplamadı.</summary>
    Acik = 0,

    /// <summary>Yönetim cevapladı, kullanıcıda.</summary>
    Yanitlandi = 1,

    /// <summary>Kapatıldı; kullanıcı yeniden yazarsa <see cref="Acik"/>'a döner.</summary>
    Kapali = 2
}

/// <summary>
/// Destek talebi. Sohbetten (<see cref="Conversation"/>) ayrıdır: orası alıcı ile satıcı
/// arasında, burası kullanıcı ile yönetim arasında. Yönetim tarafı bir Identity kullanıcısı
/// olmadığı için gönderen kimliği değil, "yönetimden mi geldi" bayrağı taşınır.
/// </summary>
public class SupportTicket : Entity
{
    public Guid UserId { get; set; }

    public required string Subject { get; set; }

    public TicketTopic Topic { get; set; }

    public TicketStatus Status { get; set; } = TicketStatus.Acik;

    /// <summary>Talep bir ilanla ilgiliyse künyesi — yönetici ilanı açmadan bakabilsin.</summary>
    public Guid? ListingId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Liste bu alana göre sıralanır.</summary>
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;

    public DateTime? ClosedAt { get; set; }

    public ICollection<SupportTicketMessage> Messages { get; set; } = [];

    /// <summary>Okunur talep numarası — kullanıcı ekranda bunu söyler.</summary>
    public string Number => "DT-" + Id.ToString("N")[..8].ToUpperInvariant();
}

public class SupportTicketMessage : Entity
{
    public Guid TicketId { get; set; }
    public SupportTicket? Ticket { get; set; }

    /// <summary>Yönetimden mi geldi? Değilse talebi açan kullanıcı yazmıştır.</summary>
    public bool FromAdmin { get; set; }

    /// <summary>Yönetim yanıtlarında yöneticinin adı; kullanıcı mesajlarında boş.</summary>
    public string? AuthorName { get; set; }

    public required string Body { get; set; }

    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    /// <summary>Karşı tarafın okuduğu an — kullanıcı mesajlarında yönetim, yanıtlarda kullanıcı.</summary>
    public DateTime? ReadAt { get; set; }
}

// — hesap askısı —

/// <summary>
/// Süreli ya da süresiz hesap askısı.
///
/// Identity'nin <c>LockoutEnd</c> alanı bunun yerini tutmuyor: orada sebep, kaydı kimin
/// koyduğu ve askının kaldırılıp kaldırılmadığı yok — ikinci bir askıda geçmişe bakılamıyor.
/// Kayıt kalıcıdır; askı kaldırılınca satır silinmez, <see cref="LiftedAt"/> işaretlenir.
/// </summary>
public class UserBan : Entity
{
    public Guid UserId { get; set; }

    /// <summary>Kullanıcıya gösterilen sebep — engellendi ekranında birebir okunur.</summary>
    public required string Reason { get; set; }

    /// <summary>Yalnızca yöneticinin gördüğü not.</summary>
    public string? InternalNote { get; set; }

    public DateTime BannedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Askının bittiği an. <c>null</c> ise süresizdir.</summary>
    public DateTime? ExpiresAt { get; set; }

    public required string BannedBy { get; set; }

    public DateTime? LiftedAt { get; set; }

    public string? LiftedBy { get; set; }

    /// <summary>Askı şu an yürürlükte mi? Süre dolduysa kayıt kalır ama etkisi biter.</summary>
    public bool IsActiveAt(DateTime utcNow) =>
        LiftedAt is null && (ExpiresAt is null || ExpiresAt > utcNow);

    public bool IsPermanent => ExpiresAt is null;
}

// — işlem defteri —

public enum ModerationActionKind
{
    IlanKaldirildi = 0,
    IlanGeriAlindi = 1,
    KullaniciAskiyaAlindi = 2,
    AskiKaldirildi = 3,
    SikayetSonuclandi = 4,
    KullaniciyaMesaj = 5,
    DestekYaniti = 6
}

/// <summary>
/// Yönetimin yaptığı her işlem bir satır. Kullanıcının hesabına dokunan bir kararın
/// kimin tarafından, ne zaman ve niçin verildiği sonradan sorulur — kayıt tutulmazsa
/// cevap yalnızca hatıralarda kalır.
/// </summary>
public class ModerationAction : Entity
{
    public ModerationActionKind Kind { get; set; }

    /// <summary>İşlemi yapan yönetici adı.</summary>
    public required string Admin { get; set; }

    public Guid? ListingId { get; set; }

    public Guid? UserId { get; set; }

    /// <summary>İşlemin gerekçesi ya da gönderilen metnin özeti.</summary>
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
