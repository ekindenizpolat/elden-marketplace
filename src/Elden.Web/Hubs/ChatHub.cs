using Elden.Web.Helpers;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Elden.Web.Hubs;

/// <summary>
/// Canlı mesajlaşma (1h): /hubs/chat. Her sohbet bir grup ("conv-{id}");
/// üyelik gruba katılırken doğrulanır, sonrası gruba yayındır.
/// </summary>
[Authorize]
public class ChatHub(MessageService messages) : Hub
{
    private Guid UserId => Context.User.UserId() ?? throw new HubException("Oturum yok.");

    /// <summary>Denetleyici de aynı grup adını kullanır — sayfadan giden mesaj canlıya düşsün.</summary>
    public static string GroupName(Guid conversationId) => $"conv-{conversationId}";

    /// <summary>
    /// Hub ve denetleyiciler aynı gövdeyi yollar — istemci tek biçim bekler.
    /// <c>type</c> sistem mesajını ayırır: o balon değil, ortada duran nottur.
    /// </summary>
    public static object MessagePayload(Guid conversationId, ChatMessageDto message) => new
    {
        id = message.Id,
        conversationId,
        senderId = message.SenderId,
        body = message.Body,
        sentAt = message.SentAt,
        type = message.Type.ToString().ToLowerInvariant()
    };

    public async Task Join(Guid conversationId)
    {
        if (!await messages.IsMemberAsync(UserId, conversationId))
        {
            throw new HubException("Sohbet bulunamadı.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(conversationId));
    }

    public async Task Send(Guid conversationId, string body)
    {
        // Üyelik servisin içinde doğrulanır — gruba katılmadan da çağrılabilse zarar veremez.
        var result = await messages.SendAsync(UserId, conversationId, body);

        if (!result.Succeeded || result.Value is not { } message)
        {
            throw new HubException(result.Errors.FirstOrDefault() ?? "Mesaj gönderilemedi.");
        }

        await Clients.Group(GroupName(conversationId)).SendAsync(
            "message", MessagePayload(conversationId, message));
    }

    /// <summary>
    /// "Yazıyor" göstergesi — kalıcı değil, yalnızca o an bağlı olanlara. Üyelik burada da
    /// doğrulanır: gruba katılmadan çağrılabildiği için, doğrulanmasa yabancı biri
    /// başkasının sohbetinde "yazıyor…" gösterebilirdi.
    /// </summary>
    public async Task Typing(Guid conversationId)
    {
        if (!await messages.IsMemberAsync(UserId, conversationId))
        {
            return;
        }

        await Clients.OthersInGroup(GroupName(conversationId)).SendAsync("typing", conversationId);
    }

    /// <summary>Karşı taraf sohbeti açıp okuyunca "Görüldü" düşer.</summary>
    public async Task Read(Guid conversationId)
    {
        var updated = await messages.MarkReadAsync(UserId, conversationId);

        if (updated > 0)
        {
            await Clients.OthersInGroup(GroupName(conversationId)).SendAsync("read", conversationId);
        }
    }
}
