// İlan verme akışı (1f): canlı önizleme, fotoğraf yükleme, sürükle-bırak sıralama,
// otomatik taslak kaydı. Sunucu her adımda tekrar doğrular — buradakiler kolaylık.
(() => {
    'use strict';

    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';

    const post = (url, body) => fetch(url, {
        method: 'POST',
        body,
        headers: { RequestVerificationToken: token() }
    });

    const form = document.querySelector('[data-draft-form]');

    // Düzenleme modunda uçlar hedef ilanı bilmeli. 1. adımda kimlik fotoğraf ızgarasında,
    // 2. ve 3. adımda formdaki gizli alanda taşınır.
    const editingId = document.querySelector('[data-photo-grid]')?.dataset.listingId
        || document.querySelector('[data-draft-form] input[name="listingId"]')?.value
        || '';
    const withListingId = (data) => {
        if (editingId) data.append('listingId', editingId);
        return data;
    };

    // — canlı önizleme —
    const preview = {
        title: document.querySelector('[data-preview-title]'),
        price: document.querySelector('[data-preview-price]'),
        place: document.querySelector('[data-preview-place]'),
        condition: document.querySelector('[data-preview-condition]')
    };

    const money = (value) => {
        const number = Number(value);
        return Number.isFinite(number) && number > 0
            ? number.toLocaleString('tr-TR', { maximumFractionDigits: 0 }) + ' TL'
            : '— TL';
    };

    document.querySelectorAll('[data-preview-source]').forEach((input) => {
        const kind = input.dataset.previewSource;

        const sync = () => {
            if (kind === 'title' && preview.title) {
                preview.title.textContent = input.value.trim() || 'Başlık buraya gelecek';
            } else if (kind === 'price' && preview.price) {
                preview.price.textContent = money(input.value);
            } else if (kind === 'district' && preview.place) {
                preview.place.textContent = (input.value.trim() || 'Konum') + ' · şimdi';
            } else if (kind === 'condition' && preview.condition && input.checked) {
                preview.condition.textContent = input.dataset.label ?? '';
                preview.condition.hidden = false;
            }
        };

        input.addEventListener('input', sync);
        input.addEventListener('change', sync);
    });

    // — il seçilince ilçe listesi süzülür —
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

            // İl değişti, ilçe artık geçersiz — önizlemedeki konumu da sıfırla.
            districtSelect.dispatchEvent(new Event('change', { bubbles: true }));
        });
    }

    // — başlık sayacı —
    document.querySelectorAll('[data-counter]').forEach((input) => {
        const target = document.getElementById(input.dataset.counter);
        input.addEventListener('input', () => {
            if (target) target.textContent = String(input.value.length);
        });
    });

    // — kategori "değiştir" —
    const categoryChange = document.querySelector('[data-category-change]');
    const categorySelect = document.querySelector('[data-category-select]');
    if (categoryChange && categorySelect) {
        categoryChange.addEventListener('click', () => {
            categorySelect.hidden = false;
            categoryChange.closest('.draft-category-path').hidden = true;
            categorySelect.focus();
        });
    }

    // — otomatik taslak kaydı —
    const postDraft = async () => {
        // Fotoğraf adımında form yoktur; fotoğraflar ekleme/silme/sıralama uçlarında zaten
        // anında kalıcılaştırılır. Düğme yine kullanıcıya açık bir başarı geri bildirimi verir.
        if (!form) {
            flash('Taslak kaydedildi.');
            return;
        }

        const data = new FormData(form);
        data.delete('__RequestVerificationToken');
        data.append('__RequestVerificationToken', token());

        // Her adım kendi ucuna yazar; aksi hâlde gönderilmeyen alanlar silinir.
        const response = await post(form.dataset.draftEndpoint || '/ilan-ver/taslak', data);

        if (!response.ok) {
            const payload = await response.json().catch(() => ({}));
            throw new Error(payload.error ?? 'Taslak kaydedilemedi.');
        }

        flash('Taslak kaydedildi.');
    };

    // Kayıtlar sıraya girer, hiçbir zaman aynı anda gitmez: iki istek çakıştığında ikisi de
    // kategori detay satırını (car_details / phone_details) oluşturmaya çalışıp
    // birincil anahtar ihlaline düşüyordu. Sıradaki kayıt formu çalışma anında okur,
    // yani bekleyen istek en güncel değerleri yazar.
    let saveChain = Promise.resolve();

    const saveDraft = () => {
        if (!form) return postDraft();

        saveChain = saveChain.catch(() => {}).then(postDraft);

        return saveChain;
    };

    let draftTimer = null;
    form?.addEventListener('input', () => {
        window.clearTimeout(draftTimer);
        draftTimer = window.setTimeout(() => { saveDraft().catch(() => {}); }, 1500);
    });

    // Kategoriye özel alanlar sunucuda üretiliyor: kategori seçilince taslağı kaydedip
    // sayfayı tazeleriz, böylece doğru alanlar (marka, model, km …) hemen görünür.
    categorySelect?.addEventListener('change', async () => {
        if (!categorySelect.value) return;
        window.clearTimeout(draftTimer);
        await saveDraft();
        window.location.reload();
    });

    // — katalogdan beslenen açılır listeler (telefon: marka, model, renk, depolama) —
    const OTHER = '__diger__';

    // "Diğer" seçilince yanındaki serbest metin kutusu açılır, seçim değişince kapanır.
    const syncOther = (select) => {
        const other = document.querySelector(`[data-choice-other="${select.dataset.choice}"]`);
        if (!other) return;

        const isOther = select.value === OTHER;
        other.hidden = !isOther;

        if (!isOther) other.value = '';
        else other.focus();
    };

    document.querySelectorAll('[data-choice]').forEach((select) => {
        select.addEventListener('change', () => syncOther(select));
    });

    // Marka değişince model listesi yeniden kurulur; markası bilinmeyen ürün doğrudan
    // "Diğer"e düşer, kullanıcı modeli kendi yazar.
    const phoneModelData = document.querySelector('[data-phone-models]');
    const brandSelect = document.querySelector('[data-choice="phone.brand"]');
    const modelSelect = document.querySelector('[data-choice="phone.model"]');

    if (phoneModelData && brandSelect && modelSelect) {
        const modelsByBrand = JSON.parse(phoneModelData.textContent);

        brandSelect.addEventListener('change', () => {
            const models = modelsByBrand[brandSelect.value] ?? [];

            modelSelect.innerHTML = '';

            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = 'Seç';
            modelSelect.append(placeholder);

            for (const name of models) {
                const option = document.createElement('option');
                option.value = name;
                option.textContent = name;
                modelSelect.append(option);
            }

            const other = document.createElement('option');
            other.value = OTHER;
            other.textContent = 'Diğer';
            modelSelect.append(other);

            // Liste boşsa seçilecek tek şey "Diğer" — kutuyu da açık getir.
            modelSelect.value = models.length === 0 ? OTHER : '';
            syncOther(modelSelect);
        });
    }

    // Araç kataloğu marka → seri → model şeklindedir. Donanım yalnızca seçilen araç için
    // tanımlı paket varsa dördüncü, zorunlu adım olarak görünür.
    const carSeriesData = document.querySelector('[data-car-series]');
    const carModelsData = document.querySelector('[data-car-models]');
    const carTrimsData = document.querySelector('[data-car-trims]');
    const carBrandSelect = document.querySelector('[data-choice="car.brand"]');
    const carSeriesSelect = document.querySelector('[data-choice="car.series"]');
    const carModelSelect = document.querySelector('[data-choice="car.model"]');
    const carTrimSelect = document.querySelector('[data-choice="car.trim"]');
    const carTrimField = document.querySelector('.car-trim-field');

    if (carSeriesData && carModelsData && carTrimsData
        && carBrandSelect && carSeriesSelect && carModelSelect && carTrimSelect && carTrimField) {
        const seriesByBrand = JSON.parse(carSeriesData.textContent);
        const modelsByBrandAndSeries = JSON.parse(carModelsData.textContent);
        const trimsByBrandSeriesAndModel = JSON.parse(carTrimsData.textContent);

        const rebuild = (select, values) => {
            select.innerHTML = '';

            const placeholder = document.createElement('option');
            placeholder.value = '';
            placeholder.textContent = 'Seç';
            select.append(placeholder);

            for (const name of values) {
                const option = document.createElement('option');
                option.value = name;
                option.textContent = name;
                select.append(option);
            }

            const other = document.createElement('option');
            other.value = OTHER;
            other.textContent = 'Diğer';
            select.append(other);
            select.value = values.length === 0 ? OTHER : '';
            syncOther(select);
        };

        const refreshTrims = () => {
            const bySeries = trimsByBrandSeriesAndModel[carBrandSelect.value];
            const trims = bySeries?.[carSeriesSelect.value]?.[carModelSelect.value] ?? [];
            const otherInput = document.querySelector('[data-choice-other="car.trim"]');

            if (trims.length === 0) {
                carTrimField.hidden = true;
                carTrimSelect.required = false;
                carTrimSelect.disabled = true;
                carTrimSelect.value = '';
                if (otherInput) {
                    otherInput.hidden = true;
                    otherInput.disabled = true;
                    otherInput.value = '';
                }
                return;
            }

            carTrimField.hidden = false;
            carTrimSelect.disabled = false;
            carTrimSelect.required = true;
            if (otherInput) otherInput.disabled = false;
            rebuild(carTrimSelect, trims);
        };

        const refreshModels = () => {
            const models = modelsByBrandAndSeries[carBrandSelect.value]?.[carSeriesSelect.value] ?? [];
            rebuild(carModelSelect, models);
            refreshTrims();
        };

        carBrandSelect.addEventListener('change', () => {
            rebuild(carSeriesSelect, seriesByBrand[carBrandSelect.value] ?? []);
            refreshModels();
        });

        carSeriesSelect.addEventListener('change', refreshModels);
        carModelSelect.addEventListener('change', refreshTrims);
    }

    // — kategori seçici: açılır liste yerine rozetler —
    // Seçilen dal aksan, üstündekiler nötr rozet; altındaki dallar kontur rozet olarak
    // listelenir. Ağaç sayfada gömülü olduğu için seviyeler ek istek olmadan gezilir.
    const picker = document.querySelector('[data-category-picker]');
    const categoryData = document.querySelector('[data-categories]');
    const caretTemplate = document.querySelector('[data-caret-template]');

    if (picker && categoryData) {
        const all = JSON.parse(categoryData.textContent);
        const bySlug = new Map(all.map((category) => [category.slug, category]));

        // Ağaç slug yolunda saklı: "elektronik/telefon/iphone" → üstü "elektronik/telefon".
        const parentOf = (slug) => (slug.includes('/') ? slug.slice(0, slug.lastIndexOf('/')) : '');
        const detailKindOf = (slug) => {
            if (slug === 'vasita/otomobil' || slug.startsWith('vasita/otomobil/')) return 'car';
            if (slug === 'elektronik/telefon' || slug.startsWith('elektronik/telefon/')) return 'phone';
            // Bilgisayarın her alt dalı farklı seçenek kataloğu kullanır. Masaüstünden
            // dizüstüne ya da bileşenlere geçerken aynı "generic" türde sayılırsa sayfa
            // yenilenmez ve önceki dalın alanları ekranda kalır.
            if (slug === 'elektronik/bilgisayar' || slug.startsWith('elektronik/bilgisayar/')) {
                return `computer:${slug}`;
            }
            return 'generic';
        };
        const childrenOf = (slug) => all.filter((category) => parentOf(category.slug) === slug);

        const ancestorsOf = (slug) => {
            const steps = [];
            for (let parent = parentOf(slug); parent; parent = parentOf(parent)) {
                const category = bySlug.get(parent);
                if (category) steps.unshift(category);
            }
            return steps;
        };

        // Seçim gizli alanda taşınır; açılır liste devre dışı kalır ki iki değer gönderilmesin.
        const value = document.createElement('input');
        value.type = 'hidden';
        value.name = 'categoryId';

        let selected = bySlug.has(picker.dataset.selected) ? picker.dataset.selected : '';
        let browseFrom = selected;
        value.value = selected ? bySlug.get(selected).id : '';

        const choose = async (slug) => {
            const previousDetailKind = selected ? detailKindOf(selected) : 'generic';

            selected = slug;
            browseFrom = slug;
            value.value = bySlug.get(slug).id;
            render();

            window.clearTimeout(draftTimer);
            await saveDraft();

            // Telefon ile bilgisayar aynı Elektronik kökünde olsa da farklı detay formları kullanır.
            // Tür değiştiğinde sunucunun yeni alan tanımlarını getirmesi için sayfayı yenile.
            if (detailKindOf(slug) !== previousDetailKind) {
                window.location.reload();
            }
        };

        const pill = (category, kind) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = `tag ${kind} draft-category-pill`;
            button.textContent = category.name;
            if (category.slug === selected) button.setAttribute('aria-current', 'true');
            button.addEventListener('click', () => choose(category.slug));
            return button;
        };

        function render() {
            picker.textContent = '';
            picker.append(value);

            if (selected) {
                const trail = document.createElement('div');
                trail.className = 'draft-category-path';

                const steps = [...ancestorsOf(selected), bySlug.get(selected)];

                steps.forEach((step, index) => {
                    const isLast = index === steps.length - 1;
                    trail.append(pill(step, isLast ? 'tag-accent' : 'tag-neutral'));

                    if (!isLast && caretTemplate) {
                        trail.append(caretTemplate.content.firstElementChild.cloneNode(true));
                    }
                });

                // "değiştir" seçimi silmez, yalnızca en üst seviyeyi tekrar açar.
                const change = document.createElement('button');
                change.type = 'button';
                change.className = 'btn btn-ghost';
                change.textContent = 'değiştir';
                change.addEventListener('click', () => { browseFrom = ''; render(); });
                trail.append(change);

                picker.append(trail);
            }

            const options = childrenOf(browseFrom);

            if (options.length > 0) {
                const row = document.createElement('div');
                row.className = 'draft-category-options';
                row.setAttribute('role', 'group');
                row.setAttribute('aria-label', selected ? 'Alt kategoriler' : 'Kategoriler');

                for (const option of options) {
                    // İz ile aynı dil: seçili dal aksan, seçilinin üstündeki dal nötr.
                    const onPath = selected === option.slug || selected.startsWith(`${option.slug}/`);
                    const kind = selected === option.slug ? 'tag-accent' : onPath ? 'tag-neutral' : 'tag-outline';

                    row.append(pill(option, kind));
                }

                picker.append(row);
            }
        }

        document.querySelectorAll('[data-category-fallback]').forEach((node) => { node.hidden = true; });
        if (categorySelect) categorySelect.disabled = true;

        picker.hidden = false;
        render();
    }

    const saveDraftButton = document.querySelector('[data-save-draft]');
    saveDraftButton?.addEventListener('click', async () => {
        const original = saveDraftButton.textContent;
        saveDraftButton.disabled = true;
        saveDraftButton.textContent = 'Kaydediliyor…';

        try {
            // Bekleyen otomatik kayıt ayrıca çalışmasın; açık kayıt kuyruğu tamamlandıktan sonra
            // kullanıcı taslaklarının bulunduğu hesap ekranına çıkılır.
            window.clearTimeout(draftTimer);
            await saveDraft();
            window.location.assign(saveDraftButton.dataset.saveDraftRedirect || '/ilanlarim?durum=taslak');
        } catch (error) {
            showError(error instanceof Error ? error.message : 'Taslak kaydedilemedi.');
            saveDraftButton.disabled = false;
            saveDraftButton.textContent = original;
        }
    });

    // — taslağı sil —
    const deleteDraftDialog = document.querySelector('[data-delete-draft-dialog]');
    const deleteDraftConfirm = document.querySelector('[data-delete-draft-confirm]');

    document.querySelectorAll('[data-delete-draft]').forEach((button) => {
        button.addEventListener('click', () => deleteDraftDialog?.showModal());
    });

    document.querySelector('[data-delete-draft-cancel]')?.addEventListener('click', () => {
        deleteDraftDialog?.close();
    });

    deleteDraftConfirm?.addEventListener('click', async () => {
        deleteDraftConfirm.disabled = true;
        deleteDraftConfirm.textContent = 'Siliniyor…';

        try {
            const response = await post('/ilan-ver/taslak/sil', withListingId(new FormData()));
            const payload = await response.json().catch(() => ({}));

            if (!response.ok) throw new Error(payload.error ?? 'Taslak silinemedi.');

            window.location.href = payload.redirectUrl || '/';
        } catch (error) {
            deleteDraftDialog?.close();
            showError(error instanceof Error ? error.message : 'Taslak silinemedi.');
            deleteDraftConfirm.disabled = false;
            deleteDraftConfirm.textContent = 'Taslağı sil';
        }
    });

    const panelEditor = document.querySelector('[data-panel-editor]');
    if (panelEditor) {
        const parts = [...panelEditor.querySelectorAll('[data-panel]')];
        const inputs = [...panelEditor.querySelectorAll('[data-panel-input]')];
        const count = panelEditor.querySelector('[data-panel-count]');
        const current = panelEditor.querySelector('[data-panel-current] span');
        const statusButtons = [...panelEditor.querySelectorAll('[data-panel-status]')];
        let selectedKey = null;

        const updatePanels = () => {
            const completed = inputs.filter((input) => input.value).length;
            if (count) count.textContent = String(completed);
            const codes = { Original: 'O', LocallyPainted: 'L', Painted: 'B', Replaced: 'D' };
            parts.forEach((part) => {
                const input = inputs.find((item) => item.dataset.panelInput === part.dataset.panel);
                part.dataset.condition = input?.value || 'Unset';
                const code = part.querySelector('.panel-code');
                if (code) code.textContent = codes[input?.value] || '';
                part.toggleAttribute('data-selected', part.dataset.panel === selectedKey);
            });
            const selectedInput = inputs.find((input) => input.dataset.panelInput === selectedKey);
            statusButtons.forEach((button) => {
                button.toggleAttribute('data-active', button.dataset.panelStatus === selectedInput?.value);
            });
        };

        const selectPart = (part) => {
            selectedKey = part.dataset.panel;
            if (current) current.textContent = part.getAttribute('aria-label');
            updatePanels();
        };

        parts.forEach((part) => {
            part.addEventListener('click', () => selectPart(part));
            part.addEventListener('keydown', (event) => {
                if (event.key === 'Enter' || event.key === ' ') {
                    event.preventDefault();
                    selectPart(part);
                }
            });
        });

        statusButtons.forEach((button) => button.addEventListener('click', () => {
            if (!selectedKey) return;
            const input = inputs.find((item) => item.dataset.panelInput === selectedKey);
            if (!input) return;
            input.value = button.dataset.panelStatus;
            input.dispatchEvent(new Event('change', { bubbles: true }));
            updatePanels();
        }));

        updatePanels();
    }

    const flash = (message) => {
        const hint = document.querySelector('[data-photo-error]');
        if (!hint) return;
        hint.hidden = false;
        hint.removeAttribute('data-error');
        hint.textContent = message;
        window.setTimeout(() => { hint.hidden = true; }, 2500);
    };

    const showError = (message) => {
        const hint = document.querySelector('[data-photo-error]');
        if (!hint) return;
        hint.hidden = false;
        hint.setAttribute('data-error', '');
        hint.textContent = message;
    };

    // — fotoğraf yükleme —
    const input = document.querySelector('[data-photo-input]');
    const grid = document.querySelector('[data-photo-grid]');
    const addButton = document.querySelector('[data-photo-add]');
    const dropzone = document.querySelector('[data-dropzone]');

    // Kapak her zaman ızgaradaki ilk fotoğraftır: sıralama değişince, fotoğraf
    // eklenince ve silinince önizleme görselini yeniden bağla.
    const syncCover = () => {
        const grid = document.querySelector('[data-photo-grid]');
        const current = document.querySelector('[data-preview-image]');
        if (!grid || !current) return;

        const cover = grid.querySelector('.draft-photo img');

        if (!cover) {
            return;
        }

        const source = cover.dataset.card ?? cover.src;

        if (current.tagName === 'IMG') {
            if (current.getAttribute('src') !== source) current.src = source;
            return;
        }

        // Yer tutucu duruyorsa gerçek görselle değiştir.
        const image = document.createElement('img');
        image.className = 'draft-preview-image';
        image.src = source;
        image.alt = '';
        image.setAttribute('data-preview-image', '');
        current.replaceWith(image);
    };

    const upload = async (files) => {
        for (const file of files) {
            const data = withListingId(new FormData());
            data.append('file', file);

            const response = await post('/ilan-ver/foto', data);

            if (!response.ok) {
                const payload = await response.json().catch(() => ({}));
                showError(payload.error ?? 'Fotoğraf yüklenemedi.');
                return;
            }

            const photo = await response.json();
            addTile(photo);
        }

        syncCover();
    };

    const addTile = (photo) => {
        if (!grid || !addButton) return;

        const figure = document.createElement('figure');
        figure.className = 'draft-photo';
        figure.draggable = true;
        figure.dataset.photoId = photo.id;

        const image = document.createElement('img');
        image.src = photo.thumbUrl;
        image.dataset.card = photo.cardUrl;
        image.alt = '';

        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'draft-photo-remove';
        remove.dataset.removePhoto = photo.id;
        remove.setAttribute('aria-label', 'Fotoğrafı kaldır');
        remove.textContent = '×';

        figure.append(image, remove);
        grid.insertBefore(figure, addButton);
        bindTile(figure);
    };

    addButton?.addEventListener('click', () => input?.click());
    dropzone?.addEventListener('click', () => input?.click());
    input?.addEventListener('change', () => {
        if (input.files?.length) upload([...input.files]);
        input.value = '';
    });

    ['dragenter', 'dragover'].forEach((type) => {
        dropzone?.addEventListener(type, (event) => {
            event.preventDefault();
            dropzone.setAttribute('data-over', '');
        });
    });

    ['dragleave', 'drop'].forEach((type) => {
        dropzone?.addEventListener(type, () => dropzone.removeAttribute('data-over'));
    });

    dropzone?.addEventListener('drop', (event) => {
        event.preventDefault();
        const files = [...(event.dataTransfer?.files ?? [])].filter((f) => f.type.startsWith('image/'));
        if (files.length) upload(files);
    });

    // — silme ve sürükle-bırak sıralama —
    let dragged = null;

    const persistOrder = async () => {
        if (!grid) return;

        const data = withListingId(new FormData());
        [...grid.querySelectorAll('.draft-photo')].forEach((tile) => data.append('ids', tile.dataset.photoId));

        await post('/ilan-ver/foto/sira', data);
    };

    const bindTile = (tile) => {
        tile.addEventListener('dragstart', () => {
            dragged = tile;
            tile.setAttribute('data-dragging', '');
        });

        tile.addEventListener('dragend', () => {
            tile.removeAttribute('data-dragging');
            dragged = null;
            // Önce ekrandaki kapağı güncelle, sonra sırayı sunucuya yaz.
            syncCover();
            persistOrder();
        });

        tile.addEventListener('dragover', (event) => {
            event.preventDefault();
            if (dragged && dragged !== tile) tile.setAttribute('data-over', '');
        });

        tile.addEventListener('dragleave', () => tile.removeAttribute('data-over'));

        tile.addEventListener('drop', (event) => {
            event.preventDefault();
            tile.removeAttribute('data-over');

            if (!dragged || dragged === tile || !grid) return;

            const tiles = [...grid.querySelectorAll('.draft-photo')];
            const from = tiles.indexOf(dragged);
            const to = tiles.indexOf(tile);

            if (from < to) {
                tile.after(dragged);
            } else {
                tile.before(dragged);
            }
        });

        tile.querySelector('[data-remove-photo]')?.addEventListener('click', async (event) => {
            event.preventDefault();
            const id = event.currentTarget.dataset.removePhoto;
            const data = withListingId(new FormData());

            const response = await post(`/ilan-ver/foto/${id}/sil`, data);

            if (response.ok) {
                tile.remove();
                syncCover();
            } else {
                showError('Fotoğraf silinemedi.');
            }
        });
    };

    grid?.querySelectorAll('.draft-photo').forEach(bindTile);

    // — açıklama / fiyat önerisi —
    // Öneri sunucudaki kayıtlı künyeye bakar: önce taslağı yaz, sonra iste. Yerel model
    // yavaş cevap verebildiği için düğme bekleme boyunca kilitli kalır. Modele
    // ulaşılamazsa yalnızca hata gösterilir — alan kendiliğinden doldurulmaz.
    document.querySelectorAll('[data-suggest]').forEach((button) => {
        const kind = button.dataset.suggest;
        const note = document.querySelector(`[data-suggest-note="${kind}"]`);
        const target = document.getElementById(kind === 'price' ? 'price' : 'description');
        // Metin kendi span'inde durur: ikon SVG'si yazarken silinmesin.
        const label = button.querySelector('[data-suggest-label]');
        const original = label?.textContent.trim() ?? '';

        const say = (message, isError) => {
            if (!note) return;
            note.hidden = false;
            note.textContent = message;
            note.toggleAttribute('data-error', Boolean(isError));
        };

        button.addEventListener('click', async () => {
            button.disabled = true;
            if (label) label.textContent = 'Öneri hazırlanıyor…';
            say('Benzer ilanlara bakılıyor, bu biraz sürebilir.', false);

            try {
                // Kaydedilmemiş alanlar öneriye giremez; bekleyen otomatik kaydı öne al.
                window.clearTimeout(draftTimer);
                await saveDraft();

                const response = await post(button.dataset.endpoint, withListingId(new FormData()));
                const body = await response.json().catch(() => null);

                if (!response.ok) {
                    say(body?.error ?? 'Öneri alınamadı.', true);
                    return;
                }

                if (kind === 'price') {
                    if (target) {
                        target.value = String(body.price);
                        target.dispatchEvent(new Event('input', { bubbles: true }));
                    }
                    say(`${body.reason} ${body.basis} · ${body.sampleSize} benzer ilan `
                        + `${money(body.low)} – ${money(body.high)} arasında.`, false);
                } else {
                    if (target) {
                        target.value = body.description;
                        target.dispatchEvent(new Event('input', { bubbles: true }));
                    }
                    say('Öneri yazıldı — kendi cümlelerinle değiştirebilirsin.', false);
                }
            } catch {
                say('Öneri alınamadı, bağlantını kontrol et.', true);
            } finally {
                button.disabled = false;
                if (label) label.textContent = original;
            }
        });
    });
})();
