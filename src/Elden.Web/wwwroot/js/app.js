// Arama ekranının (1b) etkileşimleri. Filtre durumu URL'de tutulur:
// her değişiklik formu gönderir, böylece adres paylaşılabilir ve geri tuşu çalışır.
(() => {
    'use strict';

    // — filtre değişince gönder —
    const filterForm = document.querySelector('[data-auto-submit]');
    if (filterForm) {
        let priceTimer = null;

        // Boş alanlar adrese yazılmasın: gönderim anında devre dışı bırakılır
        // (disabled alan gönderilmez, kullanıcı hiçbir şey kaybetmez).
        filterForm.addEventListener('submit', () => {
            filterForm.querySelectorAll('input[type="number"], input[type="hidden"], input[type="radio"]:checked, select').forEach((field) => {
                if (field.value === '') field.disabled = true;
            });
            const range = filterForm.querySelector('input[type="range"]');
            if (range && Number(range.value) === 0) range.disabled = true;
        });

        // Kategori artık formda değil, bağlantıyla geziliyor; dal değişince markaların
        // düşmesini adresi üreten taraf (SearchController) hallediyor — burada iş kalmadı.

        // Marka değişince önceki markaya ait model seçimi artık geçerli olmayabilir.
        // Model alanlarını bu gönderimde dışarıda bırak; yeni marka sayfasında doğru liste yeniden üretilir.
        filterForm.querySelectorAll('[data-brand-filter]').forEach((brand) => {
            brand.addEventListener('change', () => {
                filterForm
                    .querySelectorAll('[data-model-filters] input, [data-car-series-filters] input, [data-car-trim-filters] input')
                    .forEach((field) => { field.disabled = true; });
            });
        });

        // Otomobil hiyerarşisinde üst değer değişirse ona bağlı eski alt değerler bu
        // gönderimde taşınmaz; yeni sayfa doğru seçenekleri yeniden üretir.
        filterForm.querySelectorAll('[data-car-model-filter]').forEach((model) => {
            model.addEventListener('change', () => {
                filterForm
                    .querySelectorAll('[data-car-series-filters] input, [data-car-trim-filters] input')
                    .forEach((field) => { field.disabled = true; });
            });
        });

        filterForm.querySelectorAll('[data-car-series-filter]').forEach((series) => {
            series.addEventListener('change', () => {
                filterForm
                    .querySelectorAll('[data-car-trim-filters] input')
                    .forEach((field) => { field.disabled = true; });
            });
        });

        // Evet/Hayır çiftlerinde aynı anda yalnızca bir seçenek işaretlenebilir.
        // İşaretli seçeneğe tekrar basılırsa ikisi de boş kalır ve filtre uygulanmaz.
        filterForm.querySelectorAll('[data-exclusive-group]').forEach((option) => {
            option.addEventListener('change', () => {
                if (!option.checked) return;
                const group = option.dataset.exclusiveGroup;
                filterForm.querySelectorAll(`[data-exclusive-group="${group}"]`).forEach((peer) => {
                    if (peer !== option) peer.checked = false;
                });
            });
        });

        filterForm.addEventListener('change', (event) => {
            // Sayı kutuları "change"i odak kaybında verir; aralık kaydırıcısı sürüklerken.
            if (event.target.type === 'range') return;
            // Konum ekleme satırı bir süzgeç değil, seçicidir: il seçmek aramayı hemen
            // daraltmaz, yoksa ilçeye inmeye fırsat kalmadan ilin tamamı eklenirdi.
            // Gönderim "Konum ekle" düğmesindedir.
            if (event.target.hasAttribute('data-location-add')) return;
            filterForm.requestSubmit();
        });

        // Kaydırıcı bırakılınca gönder, sürüklerken yalnızca etiketi güncelle.
        const range = filterForm.querySelector('input[type="range"]');
        const note = filterForm.querySelector('.filter-note');
        if (range) {
            range.addEventListener('input', () => {
                const value = Number(range.value);
                if (note) note.textContent = value > 0 ? `${value} km çevresi` : 'Mesafe sınırı yok';
            });
            range.addEventListener('change', () => filterForm.requestSubmit());
        }

        // Fiyat kutularında yazmayı bitirince (500 ms) gönder.
        filterForm.querySelectorAll('input[type="number"]').forEach((input) => {
            input.addEventListener('input', () => {
                window.clearTimeout(priceTimer);
                priceTimer = window.setTimeout(() => filterForm.requestSubmit(), 500);
            });
        });
    }

    // — il seçilince ilçe listesi —
    // Hem nav'daki seçici hem süzgeçteki konum ekleme satırı her sayfada duruyor;
    // 973 ilçeyi her yüklemede göndermemek için il değişince uçtan istenir.
    document.querySelectorAll('[data-location-city]').forEach((city) => {
        const form = city.closest('form');
        const district = form?.querySelector(
            city.hasAttribute('data-location-add')
                ? '[data-location-district][data-location-add]'
                : '[data-location-district]');
        if (!district) return;

        city.addEventListener('change', async () => {
            district.innerHTML = '';

            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = 'Tüm ilçeler';
            district.append(placeholder);

            if (!city.value || city.value === 'tumu') {
                district.disabled = true;
                return;
            }

            try {
                const response = await fetch(`/konum/ilceler?il=${encodeURIComponent(city.value)}`);
                if (!response.ok) throw new Error();

                for (const name of await response.json()) {
                    const option = document.createElement('option');
                    option.value = name;
                    option.textContent = name;
                    district.append(option);
                }
                district.disabled = false;
            } catch {
                // Liste alınamazsa il düzeyinde seçim yine yapılabilir; ilçe kapalı kalır.
                district.disabled = true;
            }
        });
    });

    // — sıralama seçimi: seçenek değeri zaten hedef adres —
    const sort = document.querySelector('[data-sort]');
    if (sort) {
        sort.addEventListener('change', () => { window.location.href = sort.value; });
    }

    // — dar ekranda filtre sütununu aç/kapat —
    const toggle = document.querySelector('[data-filter-toggle]');
    const sidebar = document.querySelector('[data-filter-form]');
    if (toggle && sidebar) {
        toggle.addEventListener('click', () => {
            const open = sidebar.hasAttribute('data-open');
            if (open) {
                sidebar.removeAttribute('data-open');
            } else {
                sidebar.setAttribute('data-open', '');
            }
            toggle.setAttribute('aria-expanded', String(!open));
            toggle.setAttribute('aria-label', open ? 'Filtreleri aç' : 'Filtreleri kapat');
        });
    }

    // — favori: iyimser arayüz — önce boya, sonra kaydet; hata olursa geri al —
    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';

    const paintFavorite = (button, favorited) => {
        const use = button.querySelector('use');
        if (use) use.setAttribute('href', `/icons/phosphor.svg#${favorited ? 'ph-heart-fill' : 'ph-heart'}`);

        button.setAttribute('data-favorited', String(favorited));

        button.setAttribute('aria-pressed', String(favorited));

        const label = button.getAttribute('aria-label');
        if (label) {
            button.setAttribute('aria-label', favorited
                ? label.replace('favorilere ekle', 'favorilerden çıkar')
                : label.replace('favorilerden çıkar', 'favorilere ekle'));
        }

        // İlan detayındaki geniş düğmenin metni de değişir (kartlarda yok).
        const text = button.querySelector('[data-favorite-label]');
        if (text) text.textContent = favorited ? 'Kaydedildi' : 'Kaydet';
    };

    document.querySelectorAll('[data-favorite]').forEach((button) => {
        button.addEventListener('click', async () => {
            if (!document.body.dataset.authenticated) {
                window.location.href = '/giris?returnUrl=' + encodeURIComponent(location.pathname + location.search);
                return;
            }

            const id = button.dataset.favorite;
            const wasFavorited = button.dataset.favorited === 'true';

            paintFavorite(button, !wasFavorited);

            try {
                const response = await fetch(wasFavorited ? `/favori/${id}/kaldir` : `/favori/${id}`, {
                    method: 'POST',
                    headers: { RequestVerificationToken: token() }
                });
                if (!response.ok) throw new Error();
            } catch {
                paintFavorite(button, wasFavorited);
            }
        });
    });

    // — ilanlarım satır menüsü: dışına tıklayınca kapanır —
    document.addEventListener('click', (event) => {
        document.querySelectorAll('details.ml-menu[open]').forEach((menu) => {
            if (!menu.contains(event.target)) menu.removeAttribute('open');
        });
    });

    // — galeri: küçük görsele basınca ana görsel değişir —
    const hero = document.querySelector('[data-hero]');
    document.querySelectorAll('[data-hero-pick]').forEach((thumb) => {
        thumb.addEventListener('click', () => {
            if (!hero) return;
            hero.src = thumb.dataset.heroPick;
            document.querySelectorAll('[data-hero-pick]').forEach((t) => t.removeAttribute('data-current'));
            thumb.setAttribute('data-current', '');
        });
    });

    // — çıkış onayı — sol sütunu taşıyan her hesap ekranında (profil, ilanlarım, favorilerim,
    // mesajlarım). Düğme formu gönderir; betik araya girip önce pencereyi açar. Onayda
    // form.submit() çağrılır, o da "submit" olayını tetiklemez — döngüye girmez.
    const logoutForm = document.querySelector('[data-logout-form]');
    const logoutDialog = document.querySelector('[data-logout-dialog]');

    if (logoutForm && logoutDialog && typeof logoutDialog.showModal === 'function') {
        logoutForm.addEventListener('submit', (event) => {
            event.preventDefault();
            logoutDialog.showModal();
        });

        logoutDialog.querySelector('[data-logout-cancel]')
            ?.addEventListener('click', () => logoutDialog.close());
        logoutDialog.querySelector('[data-logout-confirm]')
            ?.addEventListener('click', () => logoutForm.submit());
    }

    // — paylaş —
    document.querySelectorAll('[data-share]').forEach((button) => {
        button.addEventListener('click', async () => {
            const data = { title: button.dataset.title || document.title, url: location.href };
            try {
                if (navigator.share) {
                    await navigator.share(data);
                } else {
                    await navigator.clipboard.writeText(location.href);
                    button.setAttribute('data-copied', '');
                    window.setTimeout(() => button.removeAttribute('data-copied'), 2000);
                }
            } catch { /* kullanıcı vazgeçti */ }
        });
    });

    // — akıllı arama — kategori/marka/model/ilan önerileri, klavye ile seçim.
    const smartSearch = document.querySelector('[data-smart-search]');
    const searchInput = smartSearch?.querySelector('[data-search-input]');
    const suggestionBox = smartSearch?.querySelector('[data-search-suggestions]');

    if (smartSearch && searchInput && suggestionBox) {
        let timer = null;
        let requestVersion = 0;
        let options = [];
        let active = -1;

        const closeSuggestions = () => {
            suggestionBox.hidden = true;
            suggestionBox.replaceChildren();
            searchInput.setAttribute('aria-expanded', 'false');
            options = [];
            active = -1;
        };

        const activate = (index) => {
            if (options.length === 0) return;
            active = (index + options.length) % options.length;
            options.forEach((option, optionIndex) => {
                option.toggleAttribute('data-active', optionIndex === active);
                option.setAttribute('aria-selected', optionIndex === active ? 'true' : 'false');
            });
            options[active].scrollIntoView({ block: 'nearest' });
        };

        const renderSuggestions = (items) => {
            suggestionBox.replaceChildren();
            active = -1;

            items.forEach((item) => {
                const option = document.createElement('button');
                option.type = 'button';
                option.className = 'nav-search-option';
                option.setAttribute('role', 'option');
                option.setAttribute('aria-selected', 'false');
                option.dataset.url = item.url;

                const mark = document.createElement('span');
                mark.className = 'nav-search-option-mark';
                mark.textContent = item.kind === 'listing' ? 'İ' : item.kind === 'category' ? 'K' : 'A';

                const copy = document.createElement('span');
                copy.className = 'nav-search-option-copy';
                const label = document.createElement('span');
                label.className = 'nav-search-option-label';
                label.textContent = item.label;
                const detail = document.createElement('span');
                detail.className = 'nav-search-option-detail';
                detail.textContent = item.detail;
                copy.append(label, detail);
                option.append(mark, copy);

                option.addEventListener('pointerdown', (event) => event.preventDefault());
                option.addEventListener('click', () => { window.location.href = item.url; });
                suggestionBox.append(option);
            });

            options = [...suggestionBox.querySelectorAll('.nav-search-option')];
            suggestionBox.hidden = options.length === 0;
            searchInput.setAttribute('aria-expanded', options.length > 0 ? 'true' : 'false');
        };

        const loadSuggestions = () => {
            const query = searchInput.value.trim();
            const version = ++requestVersion;
            window.clearTimeout(timer);

            if (query.length < 2) {
                closeSuggestions();
                return;
            }

            timer = window.setTimeout(async () => {
                try {
                    const response = await fetch(`/ara/oneriler?q=${encodeURIComponent(query)}`, {
                        headers: { Accept: 'application/json' }
                    });
                    if (!response.ok) throw new Error();
                    const items = await response.json();

                    // Kullanıcı bu istek sürerken yazmaya devam ettiyse eski cevap yeni
                    // sorgunun önerilerinin üstüne yazılmamalı. İsteği SQL katmanında
                    // iptal etmek yerine sonucu sessizce yok saymak LocalDB'yi kararlı tutar.
                    if (version === requestVersion) renderSuggestions(items);
                } catch {
                    if (version === requestVersion) closeSuggestions();
                }
            }, 180);
        };

        searchInput.addEventListener('input', loadSuggestions);
        searchInput.addEventListener('focus', loadSuggestions);
        searchInput.addEventListener('keydown', (event) => {
            if (event.key === 'ArrowDown' && options.length > 0) {
                event.preventDefault();
                activate(active + 1);
            } else if (event.key === 'ArrowUp' && options.length > 0) {
                event.preventDefault();
                activate(active - 1);
            } else if (event.key === 'Enter' && active >= 0) {
                event.preventDefault();
                window.location.href = options[active].dataset.url;
            } else if (event.key === 'Escape') {
                ++requestVersion;
                window.clearTimeout(timer);
                closeSuggestions();
            }
        });

        document.addEventListener('pointerdown', (event) => {
            if (!smartSearch.contains(event.target)) {
                ++requestVersion;
                window.clearTimeout(timer);
                closeSuggestions();
            }
        });
    }
})();
