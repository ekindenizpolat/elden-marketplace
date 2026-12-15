using Elden.Web.Helpers;
using Elden.Web.Hubs;
using Elden.Web.Services;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace Elden.Web.Controllers;

/// <summary>Mesajlaşma (1h). Canlı taraf ChatHub'da; bu denetleyici sayfayı kurar.</summary>
[Authorize]
public class MessagesController(MessageService messages, AccountService accounts, IHubContext<ChatHub> hub) : Controller
{
    private Guid UserId => User.RequireUserId();

    [HttpGet("/mesajlar")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "ilan")] Guid? listingId,
        [FromQuery(Name = "f")] string? filter,
        CancellationToken cancellationToken)
    {
        // İlan detayındaki "Satıcıya mesaj at": sohbeti kur (ya da bul) ve oraya git.
        if (listingId is { } id)
        {
            var started = await messages.StartConversationAsync(UserId, id, cancellationToken);

            return started.Succeeded && started.Value is { } conversationId
                ? Redirect($"/mesajlar/{conversationId}")
                : Redirect("/mesajlar");
        }

        await SetNavAsync(cancellationToken);

        return View("Mesajlar", new MessagesViewModel
        {
            Conversations = await messages.GetConversationsAsync(UserId, filter, cancellationToken),
            Filter = filter,
            ViewerId = UserId
        });
    }

    [HttpGet("/mesajlar/{id:guid}")]
    public async Task<IActionResult> Conversation(
        Guid id,
        [FromQuery(Name = "f")] string? filter,
        CancellationToken cancellationToken)
    {
        var selected = await messages.GetConversationAsync(UserId, id, cancellationToken);

        if (selected is null)
        {
            return NotFound();
        }

        // Sayfa açılırken karşı tarafın mesajları okundu sayılır; canlıdaki "Görüldü" hub'dan düşer.
        var read = await messages.MarkReadAsync(UserId, id, cancellationToken);

        if (read > 0)
        {
            await hub.Clients.Group(ChatHub.GroupName(id)).SendAsync("read", id, cancellationToken);
        }

        await SetNavAsync(cancellationToken);

        return View("Mesajlar", new MessagesViewModel
        {
            Conversations = await messages.GetConversationsAsync(UserId, filter, cancellationToken),
            Selected = selected,
            Filter = filter,
            ViewerId = UserId
        });
    }

    /// <summary>JS kapalıyken de mesaj gitsin — hub'la aynı servis çağrısı, ardından gruba yayın.</summary>
    [HttpPost("/mesajlar/{id:guid}/gonder")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(Guid id, [FromForm] string? body, CancellationToken cancellationToken)
    {
        var result = await messages.SendAsync(UserId, id, body, cancellationToken);

        if (result.Succeeded && result.Value is { } message)
        {
            await hub.Clients.Group(ChatHub.GroupName(id)).SendAsync(
                "message", ChatHub.MessagePayload(id, message), cancellationToken);
        }

        return Redirect($"/mesajlar/{id}");
    }

    /// <summary>Hesap ekranlarının ortak sol sütunu — sayfa değişince gezinme yerinde kalır.</summary>
    private async Task SetNavAsync(CancellationToken cancellationToken) =>
        ViewData["ProfileNav"] = await accounts.GetNavAsync(UserId, ProfileNav.Messages, cancellationToken);
}
