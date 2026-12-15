namespace Elden.Web.Models;

/// <summary>Mesaj türü — sistem mesajları ("İlan satıldı") sohbette farklı render edilir.</summary>
public enum MessageType
{
    Metin = 0,
    Gorsel = 1,
    Sistem = 2
}

/// <summary>Sohbet mesajı. SignalR ile canlı iletilir; ReadAt okundu bilgisini taşır.</summary>
public class Message : Entity
{
    public Guid ConversationId { get; set; }
    public Conversation? Conversation { get; set; }

    public Guid SenderId { get; set; }

    public required string Body { get; set; }
    public MessageType Type { get; set; } = MessageType.Metin;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}
