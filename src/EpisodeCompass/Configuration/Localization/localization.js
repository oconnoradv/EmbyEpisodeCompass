// Control-panel localization for Emby plugins. Self-contained: it knows nothing about the plugin that uses it, so it
// can later be replaced by a shared copy. Catalogs are keyed by the English text; missing entries show in English.
define([], function () {
    'use strict';

    // Shown when the administrator's Emby display language has no catalog; {product} is the plugin name.
    var missingTranslationNotices = {
        ar: 'لغة عرض Emby التي اخترتها غير متوفرة في {product}. تظهر لوحة التحكم باللغة الإنجليزية.',
        bg: 'Избраният език на Emby не е наличен в {product}. Контролният панел се показва на английски.',
        ca: "L'idioma de visualització d'Emby seleccionat no està disponible a {product}. El tauler de control es mostra en anglès.",
        cs: 'Vybraný jazyk rozhraní Emby není v {product} dostupný. Ovládací panel se zobrazuje anglicky.',
        da: 'Det valgte visningssprog i Emby er ikke tilgængeligt i {product}. Kontrolpanelet vises på engelsk.',
        de: 'Die gewählte Emby-Anzeigesprache ist in {product} nicht verfügbar. Das Bedienfeld wird auf Englisch angezeigt.',
        el: 'Η επιλεγμένη γλώσσα εμφάνισης του Emby δεν είναι διαθέσιμη στο {product}. Ο πίνακας ελέγχου εμφανίζεται στα αγγλικά.',
        es: 'El idioma de visualización de Emby seleccionado no está disponible en {product}. El panel de control se muestra en inglés.',
        et: 'Valitud Emby kuvakeel pole {product}is saadaval. Juhtpaneel kuvatakse inglise keeles.',
        fa: 'زبان نمایشی انتخاب‌شدهٔ Emby در {product} موجود نیست. پنل کنترل به زبان انگلیسی نمایش داده می‌شود.',
        fi: 'Valitsemasi Embyn näyttökieli ei ole käytettävissä {product}issa. Ohjauspaneeli näytetään englanniksi.',
        fr: "La langue d'affichage Emby sélectionnée n'est pas disponible dans {product}. Le panneau de contrôle est affiché en anglais.",
        gsw: 'D gwählti Emby-Aazeigesproch isch i {product} nöd verfüegbar. S Kontrollpänäl wird uf Änglisch aazeigt.',
        he: 'שפת התצוגה שנבחרה ב-Emby אינה זמינה ב-{product}. לוח הבקרה מוצג באנגלית.',
        hi: 'चुनी गई Emby प्रदर्शन भाषा {product} में उपलब्ध नहीं है। नियंत्रण पैनल अंग्रेज़ी में दिखाया गया है।',
        hr: 'Odabrani jezik prikaza Embyja nije dostupan u {product}u. Upravljačka ploča prikazuje se na engleskom.',
        hu: 'A kiválasztott Emby-megjelenítési nyelv nem érhető el a {product}ban. A vezérlőpult angolul jelenik meg.',
        id: 'Bahasa tampilan Emby yang dipilih tidak tersedia di {product}. Panel kontrol ditampilkan dalam bahasa Inggris.',
        it: 'La lingua di visualizzazione di Emby selezionata non è disponibile in {product}. Il pannello di controllo è visualizzato in inglese.',
        ja: '選択したEmbyの表示言語は{product}では利用できません。コントロールパネルは英語で表示されます。',
        kk: 'Таңдалған Emby интерфейсінің тілі {product} жүйесінде қолжетімді емес. Басқару тақтасы ағылшын тілінде көрсетіледі.',
        ko: '선택한 Emby 표시 언어를 {product}에서 사용할 수 없습니다. 제어판이 영어로 표시됩니다.',
        lt: 'Pasirinkta „Emby“ rodymo kalba „{product}“ neprieinama. Valdymo skydelis rodomas anglų kalba.',
        ms: 'Bahasa paparan Emby yang dipilih tidak tersedia dalam {product}. Panel kawalan dipaparkan dalam bahasa Inggeris.',
        nb: 'Det valgte visningsspråket i Emby er ikke tilgjengelig i {product}. Kontrollpanelet vises på engelsk.',
        nl: 'De gekozen weergavetaal van Emby is niet beschikbaar in {product}. Het bedieningspaneel wordt in het Engels weergegeven.',
        no: 'Det valgte visningsspråket i Emby er ikke tilgjengelig i {product}. Kontrollpanelet vises på engelsk.',
        pl: 'Wybrany język wyświetlania Emby nie jest dostępny w {product}. Panel sterowania jest wyświetlany po angielsku.',
        pt: 'O idioma de apresentação do Emby selecionado não está disponível no {product}. O painel de controlo é apresentado em inglês.',
        'pt-br': 'O idioma de exibição do Emby selecionado não está disponível no {product}. O painel de controle é exibido em inglês.',
        ro: 'Limba de afișare Emby selectată nu este disponibilă în {product}. Panoul de control este afișat în engleză.',
        ru: 'Выбранный язык интерфейса Emby недоступен в {product}. Панель управления отображается на английском языке.',
        sk: 'Vybraný jazyk rozhrania Emby nie je v {product} dostupný. Ovládací panel sa zobrazuje v angličtine.',
        sl: 'Izbrani jezik prikaza Emby ni na voljo v {product}. Nadzorna plošča je prikazana v angleščini.',
        sq: 'Gjuha e zgjedhur e shfaqjes së Emby nuk disponohet në {product}. Paneli i kontrollit shfaqet në anglisht.',
        sv: 'Det valda visningsspråket i Emby är inte tillgängligt i {product}. Kontrollpanelen visas på engelska.',
        th: 'ภาษาที่เลือกสำหรับการแสดงผล Emby ไม่พร้อมใช้งานใน {product} แผงควบคุมจะแสดงเป็นภาษาอังกฤษ',
        tr: 'Seçilen Emby görüntüleme dili {product} içinde kullanılamıyor. Kontrol paneli İngilizce gösteriliyor.',
        uk: 'Вибрана мова інтерфейсу Emby недоступна в {product}. Панель керування відображається англійською.',
        vi: 'Ngôn ngữ hiển thị Emby đã chọn không có trong {product}. Bảng điều khiển được hiển thị bằng tiếng Anh.',
        'zh-cn': '{product} 不支持所选的 Emby 显示语言。控制面板以英语显示。',
        'zh-hans': '{product} 不支持所选的 Emby 显示语言。控制面板以英语显示。',
        'zh-hant': '{product} 不支援所選的 Emby 顯示語言。控制面板以英文顯示。',
        'zh-hk': '{product} 不支援所選的 Emby 顯示語言。控制面板以英文顯示。',
        'zh-tw': '{product} 不支援所選的 Emby 顯示語言。控制面板以英文顯示。'
    };

    var placeholderPattern = /\{([a-zA-Z][a-zA-Z0-9_]*)\}/g;

    function normalizeLocale(value) {
        if (typeof value !== 'string') return null;
        var locale = value.trim().replace(/_/g, '-').toLowerCase();
        return /^[a-z]{2,3}(?:-[a-z0-9]{2,8})*$/.test(locale) ? locale : null;
    }

    // The administrator's Emby display language, then the page and browser languages.
    function currentLocale(globalize) {
        var value;
        try {
            value = globalize && typeof globalize.getCurrentLocale === 'function' ? globalize.getCurrentLocale() : null;
        } catch (error) {
            console.error('Unable to read the Emby display language.', error);
        }
        if (!value && document.documentElement) value = document.documentElement.lang;
        if (!value && typeof navigator !== 'undefined') value = navigator.language;
        return normalizeLocale(value) || 'en';
    }

    // Best match from available locales: exact, then shorter subtags (zh-hant-tw, zh-hant), then English.
    function resolveLocale(requested, available) {
        var locales = Object.create(null);
        available.forEach(function (value) {
            var normalized = normalizeLocale(value);
            if (normalized) locales[normalized] = value;
        });
        var locale = normalizeLocale(requested);
        var script = locale && /^[a-z]{2,3}-[a-z]{4}(?:-|$)/.test(locale);
        while (locale) {
            if (Object.prototype.hasOwnProperty.call(locales, locale)) return locales[locale];
            var separator = locale.lastIndexOf('-');
            locale = separator < 0 || (script && locale.indexOf('-') === separator) ? null : locale.substring(0, separator);
        }
        return Object.prototype.hasOwnProperty.call(locales, 'en') ? locales.en : null;
    }

    function fill(template, fields) {
        return template.replace(placeholderPattern, function (match, name) {
            return fields && Object.prototype.hasOwnProperty.call(fields, name) ? String(fields[name]) : match;
        });
    }

    function missingTranslationNotice(locale, product) {
        var resolved = resolveLocale(locale, Object.keys(missingTranslationNotices));
        var text = resolved ? missingTranslationNotices[resolved]
            : 'Your Emby display language is not available in {product}. The control panel is shown in English.';
        return fill(text, { product: product });
    }

    function placeholders(value) {
        var counts = Object.create(null);
        value.replace(placeholderPattern, function (match, name) {
            counts[name] = (counts[name] || 0) + 1;
            return match;
        });
        return counts;
    }

    function samePlaceholders(source, translated) {
        var expected = placeholders(source), actual = placeholders(translated);
        var keys = Object.keys(expected);
        return keys.length === Object.keys(actual).length && keys.every(function (key) { return actual[key] === expected[key]; });
    }

    // Throws when a catalog is not an object of non-empty strings with the same placeholders as its English keys.
    function validateCatalog(translated) {
        if (!translated || typeof translated !== 'object' || Array.isArray(translated))
            throw new Error('The translation catalog must be an object.');
        Object.keys(translated).forEach(function (key) {
            var value = translated[key];
            if (typeof value !== 'string' || !value.length || value.length > 10000)
                throw new Error('Invalid translation value: ' + key);
            if (!samePlaceholders(key, value))
                throw new Error('Translation placeholders do not match: ' + key);
        });
    }

    function escapeRegExp(text) {
        return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    }

    function createContext(translated, locale) {
        validateCatalog(translated);
        var strings = translated;
        var selected = normalizeLocale(locale) || 'en';
        var templates = null;
        var originals = new WeakMap();

        function text(key, fields) {
            return fill(Object.prototype.hasOwnProperty.call(strings, key) ? strings[key] : key, fields);
        }

        // Translates text produced elsewhere (for example by the server): an exact entry, or an entry with
        // placeholders whose fixed parts match. Unknown text is returned unchanged.
        function message(value) {
            if (typeof value !== 'string' || !value) return value;
            if (Object.prototype.hasOwnProperty.call(strings, value)) return strings[value];
            if (!templates) {
                templates = Object.keys(strings).filter(function (key) { return key.indexOf('{') >= 0; }).map(function (key) {
                    var names = [];
                    var pattern = key.split(placeholderPattern).map(function (part, index) {
                        if (index % 2) {
                            names.push(part);
                            return '([\\s\\S]+?)';
                        }
                        return escapeRegExp(part);
                    }).join('');
                    return { key: key, names: names, pattern: new RegExp('^' + pattern + '$') };
                });
            }
            for (var i = 0; i < templates.length; i++) {
                var match = templates[i].pattern.exec(value);
                if (!match) continue;
                var fields = {};
                templates[i].names.forEach(function (name, index) { fields[name] = message(match[index + 1]); });
                return fill(strings[templates[i].key], fields);
            }
            return value;
        }

        function translateNode(node, attribute) {
            var records = originals.get(node);
            if (!records) {
                records = {};
                originals.set(node, records);
            }
            var slot = attribute || '#text';
            if (!Object.prototype.hasOwnProperty.call(records, slot))
                records[slot] = attribute ? node.getAttribute(attribute) : node.textContent;
            var original = records[slot];
            if (original === null) return;
            var trimmed = original.trim();
            var next = original.replace(trimmed, text(trimmed));
            if (attribute) {
                if (node.getAttribute(attribute) !== next) node.setAttribute(attribute, next);
            } else if (node.textContent !== next) node.textContent = next;
        }

        return {
            locale: selected,
            text: text,
            message: message,
            number: function (value, options) { return new Intl.NumberFormat(selected, options).format(value); },
            date: function (value, options) { return new Intl.DateTimeFormat(selected, options).format(value); },
            // Elements marked data-l10n contain only text; data-l10n-attrs lists attributes to translate.
            renderStatic: function (root) {
                root.querySelectorAll('[data-l10n]').forEach(function (node) { translateNode(node); });
                root.querySelectorAll('[data-l10n-attrs]').forEach(function (node) {
                    node.getAttribute('data-l10n-attrs').split(/\s+/).forEach(function (attribute) {
                        if (['label', 'aria-label', 'placeholder', 'title', 'alt'].indexOf(attribute) >= 0)
                            translateNode(node, attribute);
                    });
                });
            }
        };
    }

    return {
        normalizeLocale: normalizeLocale,
        currentLocale: currentLocale,
        resolveLocale: resolveLocale,
        missingTranslationNotice: missingTranslationNotice,
        validateCatalog: validateCatalog,
        createContext: createContext
    };
});
