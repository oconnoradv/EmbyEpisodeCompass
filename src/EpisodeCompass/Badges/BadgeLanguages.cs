using System;
using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Badges
{
    /// <summary>A language the poster badge words are bundled in.</summary>
    public sealed class BadgeLanguage
    {
        public BadgeLanguage(string code, bool reviewed, bool rightToLeft, string missing, string upcoming, string continuing, string ended)
        {
            Code = code;
            Reviewed = reviewed;
            RightToLeft = rightToLeft;
            Words = new Dictionary<string, string>
            {
                [BadgeLanguages.Missing] = missing, [BadgeLanguages.Upcoming] = upcoming,
                [BadgeLanguages.Continuing] = continuing, [BadgeLanguages.Ended] = ended
            };
        }

        public string Code { get; }
        /// <summary>Checked by a fluent speaker; the others are AI-drafted.</summary>
        public bool Reviewed { get; }
        public bool RightToLeft { get; }
        /// <summary>The words as shown, by kind.</summary>
        public Dictionary<string, string> Words { get; }
    }

    /// <summary>
    /// Badge words for every Emby display language. English and German are drawn with the plugin's own stroke lettering;
    /// the other languages are rendered by the administrator's browser when the language is saved (see BadgeWordSet).
    /// </summary>
    public static class BadgeLanguages
    {
        public const string Missing = "missing";
        public const string Upcoming = "upcoming";
        public const string Continuing = "continuing";
        public const string Ended = "ended";
        public const string English = "en";
        public const string German = "de";

        public static readonly string[] Kinds = { Missing, Upcoming, Continuing, Ended };

        /// <summary>Languages the server draws itself, without browser-rendered words.</summary>
        public static bool IsBuiltIn(string code) => code == English || code == German;

        public static readonly IReadOnlyList<BadgeLanguage> All = new[]
        {
            new BadgeLanguage("en", true, false, "MISSING", "UPCOMING", "CONTINUING", "ENDED"),
            new BadgeLanguage("de", true, false, "FEHLEND", "KOMMEND", "LAUFEND", "BEENDET"),
            new BadgeLanguage("ar", false, true, "مفقودة", "قادمة", "مستمرة", "منتهية"),
            new BadgeLanguage("bg", false, false, "ЛИПСВАЩИ", "ПРЕДСТОЯЩИ", "ПРОДЪЛЖАВА", "ПРИКЛЮЧИЛ"),
            new BadgeLanguage("ca", false, false, "FALTEN", "PROPERAMENT", "EN EMISSIÓ", "FINALITZADA"),
            new BadgeLanguage("cs", false, false, "CHYBÍ", "PŘIPRAVOVANÉ", "POKRAČUJE", "UKONČENO"),
            new BadgeLanguage("da", false, false, "MANGLER", "KOMMENDE", "FORTSÆTTER", "AFSLUTTET"),
            new BadgeLanguage("el", false, false, "ΛΕΙΠΟΥΝ", "ΕΠΕΡΧΟΜΕΝΑ", "ΣΥΝΕΧΙΖΕΤΑΙ", "ΟΛΟΚΛΗΡΩΘΗΚΕ"),
            new BadgeLanguage("es", false, false, "FALTAN", "PRÓXIMOS", "EN EMISIÓN", "FINALIZADA"),
            new BadgeLanguage("et", false, false, "PUUDU", "TULEKUL", "JÄTKUB", "LÕPPENUD"),
            new BadgeLanguage("fa", false, true, "گمشده", "به‌زودی", "در حال پخش", "پایان‌یافته"),
            new BadgeLanguage("fi", false, false, "PUUTTUU", "TULOSSA", "JATKUU", "PÄÄTTYNYT"),
            new BadgeLanguage("fr", false, false, "MANQUANTS", "À VENIR", "EN COURS", "TERMINÉE"),
            new BadgeLanguage("gsw", false, false, "FÄLT", "CHUNNT", "LAUFT", "FERTIG"),
            new BadgeLanguage("he", false, true, "חסרים", "בקרוב", "משודרת", "הסתיימה"),
            new BadgeLanguage("hi", false, false, "गायब", "आगामी", "जारी", "समाप्त"),
            new BadgeLanguage("hr", false, false, "NEDOSTAJE", "USKORO", "U TIJEKU", "ZAVRŠENO"),
            new BadgeLanguage("hu", false, false, "HIÁNYZIK", "HAMAROSAN", "FOLYTATÓDIK", "BEFEJEZŐDÖTT"),
            new BadgeLanguage("id", false, false, "HILANG", "MENDATANG", "BERLANJUT", "SELESAI"),
            new BadgeLanguage("it", false, false, "MANCANTI", "IN ARRIVO", "IN CORSO", "CONCLUSA"),
            new BadgeLanguage("ja", false, false, "欠落", "近日公開", "放送中", "完結"),
            new BadgeLanguage("kk", false, false, "ЖОҚ", "АЛДАҒЫ", "ЖАЛҒАСУДА", "АЯҚТАЛДЫ"),
            new BadgeLanguage("ko", false, false, "누락", "방영 예정", "방영 중", "종영"),
            new BadgeLanguage("lt", false, false, "TRŪKSTA", "NETRUKUS", "TĘSIAMAS", "BAIGTAS"),
            new BadgeLanguage("ms", false, false, "HILANG", "AKAN DATANG", "BERTERUSAN", "TAMAT"),
            new BadgeLanguage("nb", false, false, "MANGLER", "KOMMENDE", "PÅGÅR", "AVSLUTTET"),
            new BadgeLanguage("nl", false, false, "ONTBREEKT", "BINNENKORT", "LOOPT", "AFGELOPEN"),
            new BadgeLanguage("pl", false, false, "BRAKUJE", "WKRÓTCE", "TRWA", "ZAKOŃCZONY"),
            new BadgeLanguage("pt", false, false, "EM FALTA", "EM BREVE", "EM EXIBIÇÃO", "TERMINADA"),
            new BadgeLanguage("pt-br", false, false, "FALTANDO", "EM BREVE", "EM EXIBIÇÃO", "FINALIZADA"),
            new BadgeLanguage("ro", false, false, "LIPSĂ", "ÎN CURÂND", "ÎN DESFĂȘURARE", "ÎNCHEIAT"),
            new BadgeLanguage("ru", false, false, "ПРОПУЩЕНО", "СКОРО", "ВЫХОДИТ", "ЗАВЕРШЁН"),
            new BadgeLanguage("sk", false, false, "CHÝBA", "PRIPRAVOVANÉ", "POKRAČUJE", "UKONČENÝ"),
            new BadgeLanguage("sl", false, false, "MANJKA", "KMALU", "SE NADALJUJE", "KONČANA"),
            new BadgeLanguage("sq", false, false, "MUNGOJNË", "SË SHPEJTI", "VAZHDON", "PËRFUNDUAR"),
            new BadgeLanguage("sv", false, false, "SAKNAS", "KOMMANDE", "PÅGÅR", "AVSLUTAD"),
            new BadgeLanguage("th", false, false, "ขาดหาย", "เร็วๆ นี้", "กำลังฉาย", "จบแล้ว"),
            new BadgeLanguage("tr", false, false, "EKSİK", "YAKINDA", "DEVAM EDİYOR", "SONA ERDİ"),
            new BadgeLanguage("uk", false, false, "БРАКУЄ", "НЕЗАБАРОМ", "ТРИВАЄ", "ЗАВЕРШЕНО"),
            new BadgeLanguage("vi", false, false, "THIẾU", "SẮP CHIẾU", "ĐANG CHIẾU", "ĐÃ KẾT THÚC"),
            new BadgeLanguage("zh-hans", false, false, "缺失", "即将播出", "连载中", "已完结"),
            new BadgeLanguage("zh-hant", false, false, "缺少", "即將播出", "連載中", "已完結")
        };

        // Other Emby display language codes that use one of the bundled languages.
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["no"] = "nb", ["nn"] = "nb", ["zh"] = "zh-hans", ["zh-cn"] = "zh-hans", ["zh-sg"] = "zh-hans", ["zh-tw"] = "zh-hant", ["zh-hk"] = "zh-hant",
            ["zh-mo"] = "zh-hant", ["pt-pt"] = "pt"
        };

        private static readonly Dictionary<string, BadgeLanguage> ByCode =
            All.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);

        /// <summary>The bundled language for an Emby locale such as "de-CH" or "zh-TW"; null when none fits.</summary>
        public static BadgeLanguage Resolve(string locale)
        {
            var code = (locale ?? "").Trim().Replace('_', '-').ToLowerInvariant();
            while (code.Length > 0)
            {
                if (Aliases.TryGetValue(code, out var alias)) code = alias;
                if (ByCode.TryGetValue(code, out var language)) return language;
                var cut = code.LastIndexOf('-');
                code = cut < 0 ? "" : code.Substring(0, cut);
            }
            return null;
        }

        /// <summary>Only exact bundled codes are saved.</summary>
        public static BadgeLanguage Find(string code) =>
            code != null && ByCode.TryGetValue(code, out var language) ? language : null;
    }
}
