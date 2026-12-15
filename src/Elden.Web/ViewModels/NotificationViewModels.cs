using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>Listedeki tek satır. Metin kayıttan gelir — ekran yalnızca ikonu ve zamanı biçimler.</summary>
public record NotificationRowDto(
    Guid Id,
    NotificationKind Kind,
    string Title,
    string? Body,
    string? Url,
    DateTime CreatedAt,
    bool IsRead)
{
    /// <summary>Satırın ikonu — sprite'taki ad.</summary>
    public string Icon => Kind switch
    {
        NotificationKind.YeniMesaj => "chat-circle-dots",
        NotificationKind.FiyatDegisti => "trend-up",
        NotificationKind.IlanYayindanKalkti => "clock",
        NotificationKind.IlanReddedildi => "eye-slash",
        NotificationKind.IlanGeriYayinda => "check-circle",
        NotificationKind.HesapAskida => "lock-key",
        NotificationKind.HesapAcildi => "lock-key-open",
        NotificationKind.DestekYaniti => "envelope-simple",
        NotificationKind.SikayetSonucu => "check-circle",
        _ => "bell"
    };

    /// <summary>
    /// Uyarı sayılan bildirimler (askı, ilan kaldırma) satırda ayrı boyanır: iyi haberle
    /// kötü haber aynı görünürse kullanıcı kötü haberi kaçırıyor.
    /// </summary>
    public bool IsWarning => Kind is NotificationKind.HesapAskida
        or NotificationKind.IlanReddedildi
        or NotificationKind.IlanYayindanKalkti;
}

public record NotificationListViewModel(
    IReadOnlyList<NotificationRowDto> Items,
    int UnreadCount,
    bool OnlyUnread)
{
    public bool HasAny => Items.Count > 0;
}
