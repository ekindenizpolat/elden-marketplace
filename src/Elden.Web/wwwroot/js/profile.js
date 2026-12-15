// Profil (/profil): il→ilçe süzme, profil fotoğrafı yükleme ve çıkış onayı.
// Üçü de kolaylık katmanı — betik çalışmazsa sayfa yine kullanılabilir kalır.
(() => {
    'use strict';

    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';

    const post = (url, body) => fetch(url, {
        method: 'POST',
        body,
        headers: { RequestVerificationToken: token() }
    });

    // — il seçilince ilçe listesi süzülür (1f'deki davranışın aynısı, veri sayfaya gömülü) —
    const citySelect = document.querySelector('[data-city]');
    const districtSelect = document.querySelector('[data-district]');
    const districtData = document.querySelector('[data-districts]');

    if (citySelect && districtSelect && districtData) {
        const byProvince = JSON.parse(districtData.textContent);

        citySelect.addEventListener('change', () => {
            const districts = byProvince[citySelect.value] ?? [];

            districtSelect.innerHTML = '';
            districtSelect.disabled = districts.length === 0;

            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = citySelect.value ? 'İlçe seç' : 'Önce il seç';
            districtSelect.append(placeholder);

            for (const name of districts) {
                const option = document.createElement('option');
                option.value = name;
                option.textContent = name;
                districtSelect.append(option);
            }
        });
    }

    // — profil fotoğrafı —
    const avatarInput = document.querySelector('[data-avatar-input]');
    const pickButton = document.querySelector('[data-avatar-pick]');
    const removeButton = document.querySelector('[data-avatar-remove]');
    const note = document.querySelector('[data-avatar-note]');

    const showNote = (message, isError) => {
        if (!note) return;
        note.hidden = false;
        note.textContent = message;
        note.toggleAttribute('data-error', Boolean(isError));

        if (!isError) window.setTimeout(() => { note.hidden = true; }, 2500);
    };

    // Fotoğraf hem kartta hem sol sütunda görünür; ikisi de yerinde değişir.
    // Baş harf halkası <div>, fotoğraf <img> — eleman türü değiştiği için düğüm değiştirilir.
    const paintAvatar = (url) => {
        document.querySelectorAll('.profile-avatar, .profile-side-avatar').forEach((current) => {
            const shell = current.classList.contains('profile-avatar') ? 'profile-avatar' : 'profile-side-avatar';
            const initials = current.dataset.initials ?? '';

            const next = document.createElement(url ? 'img' : 'div');
            next.className = url ? `${shell} avatar-photo` : shell;
            next.setAttribute('aria-hidden', 'true');
            next.dataset.initials = initials;

            if (url) {
                next.src = url;
                next.alt = '';
            } else {
                next.textContent = initials;
            }

            current.replaceWith(next);
        });

        if (removeButton) removeButton.hidden = !url;

        const label = document.querySelector('[data-avatar-pick-label]');
        if (label) label.textContent = url ? 'Fotoğrafı değiştir' : 'Fotoğraf ekle';
    };

    pickButton?.addEventListener('click', () => avatarInput?.click());

    avatarInput?.addEventListener('change', async () => {
        const file = avatarInput.files?.[0];
        avatarInput.value = '';

        if (!file) return;

        const data = new FormData();
        data.append('file', file);

        pickButton?.setAttribute('disabled', '');

        try {
            const response = await post('/profil/foto', data);
            const payload = await response.json().catch(() => ({}));

            if (!response.ok) {
                showNote(payload.error ?? 'Fotoğraf yüklenemedi.', true);
                return;
            }

            paintAvatar(payload.url);
            showNote('Fotoğrafın güncellendi.');
        } catch {
            showNote('Bağlantı kurulamadı, tekrar dener misin?', true);
        } finally {
            pickButton?.removeAttribute('disabled');
        }
    });

    removeButton?.addEventListener('click', async () => {
        removeButton.setAttribute('disabled', '');

        try {
            const response = await post('/profil/foto/sil', new FormData());

            if (!response.ok) {
                showNote('Fotoğraf silinemedi.', true);
                return;
            }

            paintAvatar(null);
            showNote('Fotoğrafın kaldırıldı.');
        } catch {
            showNote('Bağlantı kurulamadı, tekrar dener misin?', true);
        } finally {
            removeButton.removeAttribute('disabled');
        }
    });

})();
