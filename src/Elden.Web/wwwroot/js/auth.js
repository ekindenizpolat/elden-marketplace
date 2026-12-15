// Hesap ekranlarının etkileşimleri (2a, 2b, 2c).
// Sunucu doğrulaması asıl kapıdır; buradakiler yalnızca anlık geri bildirim.
(() => {
    'use strict';

    const SPRITE = '/icons/phosphor.svg#ph-';

    const setIcon = (element, name) => {
        const use = element.querySelector('use');
        if (use) {
            use.setAttribute('href', SPRITE + name);
        }
    };

    // — şifre göster/gizle —
    document.querySelectorAll('[data-password-toggle]').forEach((toggle) => {
        const input = toggle.parentElement.querySelector('[data-password]');
        if (!input) return;

        toggle.addEventListener('click', () => {
            const shown = input.type === 'text';
            input.type = shown ? 'password' : 'text';
            toggle.setAttribute('aria-label', shown ? 'Şifreyi göster' : 'Şifreyi gizle');
            setIcon(toggle, shown ? 'eye' : 'eye-slash');
            input.focus();
        });
    });

    // — şifre gücü: 4 bölme, kayıt formundaki üç ölçüt —
    const rules = {
        length: (value) => value.length >= 8,
        digit: (value) => /[0-9]/.test(value),
        upper: (value) => /[A-ZÇĞİÖŞÜ]/.test(value)
    };

    const strengthTexts = [
        'Biraz daha uzun olsun.',
        'Bir rakam ve bir büyük harf ekle.',
        'Az kaldı — bir ölçüt daha.',
        'Güçlü şifre 👌'
    ];

    document.querySelectorAll('[data-strength-source]').forEach((input) => {
        const field = input.closest('.field');
        const meter = field?.querySelector('[data-strength-meter]');
        const ruleList = field?.querySelector('[data-strength-rules]');
        const text = field?.querySelector('[data-strength-text]');

        const update = () => {
            const value = input.value;
            const met = Object.entries(rules).filter(([, test]) => test(value));

            // 4. bölme: üç ölçüt tamam + 12 karakter.
            let score = met.length;
            if (score === 3 && value.length >= 12) score = 4;
            if (value.length === 0) score = 0;

            meter?.querySelectorAll('span').forEach((segment, index) => {
                if (index < score) {
                    segment.setAttribute('data-on', '');
                } else {
                    segment.removeAttribute('data-on');
                }
            });

            ruleList?.querySelectorAll('[data-rule]').forEach((chip) => {
                const passed = rules[chip.dataset.rule](value);
                if (passed) {
                    chip.setAttribute('data-met', '');
                } else {
                    chip.removeAttribute('data-met');
                }
                setIcon(chip, passed ? 'check' : 'circle');
            });

            if (text) {
                text.textContent = value.length === 0 ? '' : strengthTexts[Math.max(score - 1, 0)];
            }
        };

        input.addEventListener('input', update);
        update();
    });

    // — TR telefon maskesi: 5xx xxx xx xx —
    document.querySelectorAll('[data-phone-mask]').forEach((input) => {
        input.addEventListener('input', () => {
            const digits = input.value.replace(/\D/g, '').replace(/^0+/, '').slice(0, 10);
            const groups = [digits.slice(0, 3), digits.slice(3, 6), digits.slice(6, 8), digits.slice(8, 10)];
            input.value = groups.filter(Boolean).join(' ');
        });
    });

    // — e-posta müsaitlik kontrolü, 400 ms debounce —
    document.querySelectorAll('[data-email-check]').forEach((input) => {
        const field = input.closest('.field');
        const state = field?.querySelector('[data-email-state]');
        const message = field?.querySelector('[data-email-message]');
        let timer = null;
        let request = null;

        const show = (available) => {
            if (state) {
                state.hidden = false;
                state.dataset.state = available ? 'free' : 'taken';
                setIcon(state, available ? 'check-circle' : 'x');
            }
            if (message) {
                message.hidden = available;
                message.dataset.state = available ? 'free' : 'taken';
                message.textContent = available ? '' : 'Bu e-posta zaten kayıtlı. Giriş yapmayı dener misin?';
            }
        };

        const hide = () => {
            if (state) state.hidden = true;
            if (message) message.hidden = true;
        };

        input.addEventListener('input', () => {
            window.clearTimeout(timer);
            request?.abort();
            hide();

            const value = input.value.trim();
            if (!/^\S+@\S+\.\S+$/.test(value)) return;

            timer = window.setTimeout(() => {
                request = new AbortController();
                fetch('/hesap/eposta-musait?email=' + encodeURIComponent(value), { signal: request.signal })
                    .then((response) => (response.ok ? response.json() : null))
                    .then((data) => data && show(data.available))
                    .catch(() => { /* iptal ya da ağ hatası — sessiz geç */ });
            }, 400);
        });
    });

    // — 6 haneli kod: otomatik ilerleme, geri silme, yapıştırma —
    const codeGroup = document.querySelector('[data-code-inputs]');
    if (codeGroup) {
        const boxes = [...codeGroup.querySelectorAll('input')];
        const hidden = document.querySelector('[data-code-value]');

        const sync = () => {
            if (hidden) hidden.value = boxes.map((box) => box.value).join('');
        };

        const fill = (digits) => {
            boxes.forEach((box, index) => { box.value = digits[index] ?? ''; });
            sync();
            const next = boxes[Math.min(digits.length, boxes.length - 1)];
            next?.focus();
        };

        boxes.forEach((box, index) => {
            box.addEventListener('input', () => {
                box.value = box.value.replace(/\D/g, '').slice(0, 1);
                sync();
                if (box.value && index < boxes.length - 1) boxes[index + 1].focus();
            });

            box.addEventListener('keydown', (event) => {
                if (event.key === 'Backspace' && !box.value && index > 0) {
                    boxes[index - 1].focus();
                    event.preventDefault();
                } else if (event.key === 'ArrowLeft' && index > 0) {
                    boxes[index - 1].focus();
                    event.preventDefault();
                } else if (event.key === 'ArrowRight' && index < boxes.length - 1) {
                    boxes[index + 1].focus();
                    event.preventDefault();
                }
            });

            box.addEventListener('paste', (event) => {
                const digits = (event.clipboardData?.getData('text') ?? '').replace(/\D/g, '').slice(0, 6);
                if (!digits) return;
                event.preventDefault();
                fill(digits);
            });
        });

        boxes[0]?.focus();
    }

    // — yeniden gönder geri sayımı (60 sn) —
    document.querySelectorAll('[data-resend]').forEach((button) => {
        let remaining = Number.parseInt(button.dataset.seconds ?? '0', 10);
        const label = button.textContent.trim();

        const tick = () => {
            if (remaining <= 0) {
                button.disabled = false;
                button.textContent = label;
                return;
            }

            button.disabled = true;
            const minutes = Math.floor(remaining / 60);
            const seconds = String(remaining % 60).padStart(2, '0');
            button.textContent = `${label} (${minutes}:${seconds})`;
            remaining -= 1;
            window.setTimeout(tick, 1000);
        };

        tick();
    });
})();
