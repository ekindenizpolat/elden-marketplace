// Hata geri bildirimi: özet kutusunu göze sokar, hatalı alanı işaretler.
//
// Sunucu ModelState'i _AuthErrors partial'ında JSON olarak sayfaya bırakır. Buradaki iş,
// o alan adlarını formdaki girdilerle eşleyip işaretlemek: her formu tek tek elden
// geçirmeden bütün ekranlarda aynı davranış çıksın.
(function () {
    'use strict';

    var payload = document.querySelector('[data-field-errors]');
    var box = document.querySelector('.alert-error');

    /** Alan adına karşılık gelen girdi — radyo grubunda ilki yeter. */
    function fieldOf(name) {
        return document.querySelector(
            '[name="' + name + '"], [name="' + name.toLowerCase() + '"]');
    }

    function mark(name, message) {
        var field = fieldOf(name);

        if (!field) {
            return null;
        }

        field.classList.add('is-invalid');
        field.setAttribute('aria-invalid', 'true');

        // Mesaj alanın kendi kutusunun altına düşer; kutu yoksa girdinin hemen ardına.
        var holder = field.closest('.field') || field.parentElement;

        if (holder && !holder.querySelector('.field-error')) {
            var note = document.createElement('p');
            note.className = 'field-error';
            note.textContent = message;
            holder.appendChild(note);
        }

        return field;
    }

    var first = null;

    if (payload) {
        var errors = {};

        try {
            errors = JSON.parse(payload.textContent || '{}');
        } catch (error) {
            errors = {};
        }

        Object.keys(errors).forEach(function (name) {
            var marked = mark(name, errors[name]);

            if (marked && !first) {
                first = marked;
            }
        });
    }

    // Uzun formda hata kutusu ekranın dışında kalabiliyor; kullanıcı boşuna arıyor.
    var target = first || box;

    if (!target) {
        return;
    }

    target.scrollIntoView({ block: 'center', behavior: 'smooth' });

    // Odak yalnızca alana verilir: kutuya odaklanmak ekran okuyucuda metni tekrarlatır
    // (kutu zaten role="alert", kendiliğinden okunuyor).
    if (first) {
        first.focus({ preventScroll: true });
    }
}());
