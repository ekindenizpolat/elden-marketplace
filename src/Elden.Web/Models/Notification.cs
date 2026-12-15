namespace Elden.Web.Models;

/// <summary>
/// Bildirimin konusu. Metin bildirimin kendisinde saklanır (aşağıya bakın); tür yalnızca
/// ikonu, rengi ve süzgeç sekmesini seçer.
/// </summary>
public enum NotificationKind
{
    /// <summary>Sohbete yeni mesaj düştü.</summary>
    YeniMesaj = 0,

    /// <summary>Favorilenen ilanın fiyatı değişti.</summary>
    FiyatDegisti = 1,

    /// <summary>İlanın süresi doldu ya da kota nedeniyle yayından düştü.</summary>
    IlanYayindanKalkti = 2,

    /// <summary>İlan yönetim tarafından yayından kaldırıldı.</summary>
    IlanReddedildi = 3,

    /// <summary>Yayından kaldırılan ilan geri alındı.</summary>
    IlanGeriYayinda = 4,

    /// <summary>Hesap süreli ya da süresiz askıya alındı.</summary>
    HesapAskida = 5,

    /// <summary>Askı kaldırıldı.</summary>
    HesapAcildi = 6,

    /// <summary>Destek talebine yanıt geldi.</summary>
    DestekYaniti = 7,

    /// <summary>Gönderilen şikayet sonuçlandı.</summary>
    SikayetSonucu = 8,

    /// <summary>Yönetimin doğrudan yazdığı mesaj — başka bir olaya bağlı değil.</summary>
    YonetimMesaji = 9
}

/// <summary>
/// Kullanıcıya düşen tek bir bildirim ("Mesajın var", "Favorinin fiyatı düştü").
///
/// Metin <b>kayda yazılır</b>, gösterim anında üretilmez: bildirim geçmişte olmuş bir olayı
/// anlatır. Kaynağı sonradan değişirse (ilan başlığı düzeltilir, satıcı adını değiştirir)
/// bildirimin anlattığı an değişmemeli. Aynı sebeple bağlantı da (<see cref="Url"/>) o anki
/// adresle donar.
/// </summary>
public class Notification : Entity
{
    /// <summary>Bildirimi görecek kişi.</summary>
    public Guid UserId { get; set; }

    public NotificationKind Kind { get; set; }

    /// <summary>Listedeki kalın satır — tek cümle.</summary>
    public required string Title { get; set; }

    /// <summary>İkinci satır: ayrıntı. Boş bırakılabilir.</summary>
    public string? Body { get; set; }

    /// <summary>Tıklayınca gidilecek uygulama içi adres ("/mesajlar/{id}"). Yoksa satır tıklanmaz.</summary>
    public string? Url { get; set; }

    /// <summary>
    /// Bildirimi doğuran ilan. Yalnızca kaynağı toplu temizlemek ve "aynı ilan için ikinci
    /// kez okunmamış bildirim yazma" kuralı için tutulur; metin buradan üretilmez.
    /// </summary>
    public Guid? ListingId { get; set; }
    public Listing? Listing { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Okunma anı. Boş olduğu sürece zil rozetinde sayılır.</summary>
    public DateTime? ReadAt { get; set; }

    public bool IsRead => ReadAt is not null;
}
