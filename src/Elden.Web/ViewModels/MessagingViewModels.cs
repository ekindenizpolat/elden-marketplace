using Elden.Web.Models;

namespace Elden.Web.ViewModels;

/// <summary>Sol sütundaki sohbet satırı (1h).</summary>
public record ConversationRowDto(
    Guid Id,
    string CounterpartName,
    string CounterpartInitials,
    string ListingTitle,
    string? ListingThumbUrl,
    string LastMessagePreview,
    DateTime LastMessageAt,
    int UnreadCount,
    /// <summary>Bu sohbette ben alıcı mıyım? "Alıyorum/Satıyorum" süzgeci buna bakar.</summary>
    bool IAmBuyer,
    /// <summary>Konuşulan ilanın durumu — satılmış ilan satırda işaretlenir.</summary>
    ListingStatus ListingStatus);

public record ChatMessageDto(
    Guid Id,
    Guid SenderId,
    string Body,
    DateTime SentAt,
    DateTime? ReadAt,
    bool Mine,
    /// <summary>Sistem mesajı ("ilan satıldı") balon değil, ortada duran not olarak çizilir.</summary>
    MessageType Type = MessageType.Metin)
{
    public bool IsSystem => Type == MessageType.Sistem;
}

/// <summary>
/// Sohbete düşen sistem mesajı + hangi sohbete düştüğü. İlan durumunu değiştiren
/// denetleyici bunu SignalR grubuna yayınlar; açık sohbet anında görür.
/// </summary>
public record PostedSystemMessage(Guid ConversationId, ChatMessageDto Message);

/// <summary>Açık sohbet: mesajlar + sağ sütundaki ilan kartı + karşı taraf.</summary>
public record ConversationDetailDto(
    Guid Id,
    Guid ListingId,
    string ListingTitle,
    string ListingSlug,
    decimal ListingPrice,
    string? ListingCoverUrl,
    ListingCondition? ListingCondition,
    ListingStatus ListingStatus,
    Guid CounterpartId,
    string CounterpartName,
    string CounterpartInitials,
    string? CounterpartAvatarUrl,
    DateTime? CounterpartLastSeenAt,
    bool IAmBuyer,
    IReadOnlyList<ChatMessageDto> Messages);

/// <summary>Mesajlaşma ekranının (1h) tamamı: sol liste + seçili sohbet.</summary>
public class MessagesViewModel
{
    public required IReadOnlyList<ConversationRowDto> Conversations { get; init; }
    public ConversationDetailDto? Selected { get; init; }
    public string? Filter { get; init; }
    public required Guid ViewerId { get; init; }
}
