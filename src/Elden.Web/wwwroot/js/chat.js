// Mesajlaşma (1h): SignalR ile canlı mesaj, "yazıyor" göstergesi, okundu bilgisi.
// Bağlantı yoksa form klasik POST ile çalışmaya devam eder — sayfa yenilenir, mesaj yine gider.
(() => {
    'use strict';

    const root = document.querySelector('[data-chat]');
    if (!root) return;

    // — sol sütun: mesajlarda ara (istemci tarafı süzme) —
    const search = document.querySelector('[data-chat-search]');
    search?.addEventListener('input', () => {
        const term = search.value.trim().toLocaleLowerCase('tr');
        document.querySelectorAll('.chat-row').forEach((row) => {
            row.hidden = term !== '' && !row.textContent.toLocaleLowerCase('tr').includes(term);
        });
    });

    const conversationId = root.dataset.conversationId;
    if (!conversationId || typeof signalR === 'undefined') return;

    const viewerId = root.dataset.viewerId;
    const messages = document.querySelector('[data-chat-messages]');
    const form = document.querySelector('[data-chat-form]');
    const input = document.querySelector('[data-chat-input]');
    const presence = document.querySelector('[data-chat-presence]');
    const seenLabel = document.querySelector('[data-chat-seen]');

    const scrollToEnd = () => { if (messages) messages.scrollTop = messages.scrollHeight; };
    scrollToEnd();

    // — hazır yanıt çipleri: tıklayınca mesaj kutusuna yazılır —
    document.querySelectorAll('[data-quick-reply]').forEach((chip) => {
        chip.addEventListener('click', () => {
            if (!input) return;
            input.value = chip.textContent.trim();
            input.focus();
        });
    });

    const timeOf = (iso) => new Date(iso).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });

    const appendMessage = (message) => {
        if (!messages) return;

        // Sistem mesajı ("ilan satıldı") kimsenin balonu değil: ortada duran not.
        const system = message.type === 'sistem';
        const mine = !system && message.senderId === viewerId;

        const node = document.createElement('div');

        if (system) {
            node.className = 'chat-system';
        } else {
            node.className = mine ? 'chat-bubble chat-bubble-mine' : 'chat-bubble chat-bubble-theirs';
            node.dataset.messageId = message.id;
            node.dataset.mine = String(mine);
        }

        node.textContent = message.body;

        // "Görüldü" etiketi hep en sonda durur; yeni balon onun önüne girer.
        if (seenLabel) {
            messages.insertBefore(node, seenLabel);
            if (mine) seenLabel.hidden = true; // yeni mesajım henüz görülmedi
        } else {
            messages.append(node);
        }

        scrollToEnd();
    };

    const connection = new signalR.HubConnectionBuilder()
        .withUrl('/hubs/chat')
        .withAutomaticReconnect()
        .build();

    connection.on('message', (message) => {
        if (message.conversationId !== conversationId) return;

        appendMessage(message);

        // Sohbet açıkken gelen mesaj anında okundu — karşı tarafa "Görüldü" düşer.
        if (message.senderId !== viewerId) {
            connection.invoke('Read', conversationId).catch(() => {});
        }
    });

    let typingTimer = null;
    connection.on('typing', () => {
        if (!presence) return;
        const previous = presence.dataset.original ?? (presence.dataset.original = presence.textContent);
        presence.textContent = 'yazıyor…';
        window.clearTimeout(typingTimer);
        typingTimer = window.setTimeout(() => { presence.textContent = previous; }, 2500);
    });

    connection.on('read', () => {
        // Karşı taraf okudu: son mesajımın altına "Görüldü" düşür.
        if (!seenLabel || !messages) return;
        const lastMine = [...messages.querySelectorAll('[data-mine="true"]')].pop();
        if (!lastMine) return;
        seenLabel.textContent = `${timeOf(new Date().toISOString())} · Görüldü`;
        seenLabel.hidden = false;
        messages.append(seenLabel);
        scrollToEnd();
    });

    let connected = false;

    connection.start()
        .then(() => connection.invoke('Join', conversationId))
        .then(() => { connected = true; return connection.invoke('Read', conversationId); })
        .catch(() => { /* bağlantı yok — form klasik POST ile çalışır */ });

    connection.onreconnected(() => {
        connection.invoke('Join', conversationId).catch(() => {});
    });

    // — gönder: bağlıyken hub üzerinden, değilken klasik form POST —
    form?.addEventListener('submit', (event) => {
        if (!connected || connection.state !== signalR.HubConnectionState.Connected) return;

        event.preventDefault();
        const body = input?.value.trim();
        if (!body) return;

        input.value = '';
        connection.invoke('Send', conversationId, body).catch(() => {
            // Gitmedi: metni geri koy, kullanıcı tekrar denesin.
            input.value = body;
        });
    });

    // — "yazıyor" sinyali: saniyede en fazla bir kez —
    let lastTyping = 0;
    input?.addEventListener('input', () => {
        const now = Date.now();
        if (!connected || now - lastTyping < 1000) return;
        lastTyping = now;
        connection.invoke('Typing', conversationId).catch(() => {});
    });
})();
