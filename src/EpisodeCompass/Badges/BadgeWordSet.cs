using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EpisodeCompass.Server;

namespace EpisodeCompass.Badges
{
    /// <summary>
    /// A badge word drawn by the administrator's browser with its own fonts: grayscale coverage, one byte per pixel.
    /// The server only copies these bytes into a mask; it never decodes an uploaded image format.
    /// </summary>
    public sealed class WordBitmap
    {
        /// <summary>Rows cover the badge text row, from 1.5 units above capitals to 1.5 units below the baseline.</summary>
        public const int Height = 64;
        public const int MaxWidth = 640;
        public const int MaxText = 40;

        public string Text { get; set; }
        public int Width { get; set; }
        /// <summary>Width × Height coverage bytes, row by row, in base64.</summary>
        public string Pixels { get; set; }
        /// <summary>The count goes on the right of a right-to-left word.</summary>
        public bool RightToLeft { get; set; }

        /// <summary>The coverage bytes, or null with a reason when the word is unusable.</summary>
        public byte[] Decode(out string problem)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(Text) || Text.Length > MaxText) problem = "The word must be 1 to " + MaxText + " characters.";
            else if (Width < 1 || Width > MaxWidth) problem = "The drawn word must be 1 to " + MaxWidth + " pixels wide.";
            else if (Pixels == null || Pixels.Length > (MaxWidth * Height + 2) / 3 * 4) problem = "The drawn word is missing or too large.";
            if (problem != null) return null;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(Pixels); }
            catch (FormatException)
            {
                problem = "The drawn word is not valid pixel data.";
                return null;
            }
            if (bytes.Length != Width * Height) problem = "The drawn word has the wrong number of pixels.";
            else if (bytes.All(b => b == 0)) problem = "The drawn word is blank.";
            return problem == null ? bytes : null;
        }
    }

    /// <summary>One badge word as the renderer draws it: stroke lettering, or a browser-drawn mask.</summary>
    public sealed class BadgeWord
    {
        /// <summary>Text for the built-in stroke lettering; null for a mask.</summary>
        public string Stroked { get; set; }
        public byte[] Coverage { get; set; }
        public int Width { get; set; }
        public bool RightToLeft { get; set; }
    }

    /// <summary>
    /// The words drawn on badges. English and German use the built-in lettering. Another language is used only once
    /// all four of its words were drawn by the browser and saved; until then badges stay English. Administrator
    /// overrides replace single words.
    /// </summary>
    public sealed class BadgeWordSet
    {
        private readonly Dictionary<string, BadgeWord> words = new Dictionary<string, BadgeWord>();

        public BadgeWordSet(string language, string renderedLanguage = null, IDictionary<string, WordBitmap> rendered = null,
            IDictionary<string, WordBitmap> overrides = null)
        {
            var chosen = BadgeLanguages.Find(language) ?? BadgeLanguages.Find(BadgeLanguages.English);
            var drawn = new Dictionary<string, BadgeWord>();
            if (!BadgeLanguages.IsBuiltIn(chosen.Code) && renderedLanguage == chosen.Code && rendered != null)
                foreach (var kind in BadgeLanguages.Kinds)
                    if (rendered.TryGetValue(kind, out var bitmap) && Mask(bitmap) is BadgeWord mask) drawn[kind] = mask;
            var complete = BadgeLanguages.IsBuiltIn(chosen.Code) || drawn.Count == BadgeLanguages.Kinds.Length;
            if (!complete) drawn.Clear();
            Language = complete ? chosen.Code : BadgeLanguages.English;
            var strokes = BadgeLanguages.Find(BadgeLanguages.IsBuiltIn(Language) ? Language : BadgeLanguages.English);

            var key = new StringBuilder("l=").Append(Language);
            foreach (var kind in BadgeLanguages.Kinds)
            {
                BadgeWord word;
                string source;
                if (overrides != null && overrides.TryGetValue(kind, out var custom) && Mask(custom) is BadgeWord mask)
                {
                    word = mask;
                    source = "o";
                }
                else if (drawn.TryGetValue(kind, out word)) source = "r";
                else
                {
                    words[kind] = new BadgeWord { Stroked = strokes.Words[kind] };
                    continue;
                }
                words[kind] = word;
                key.Append('|').Append(kind[0]).Append(source).Append(word.RightToLeft ? "<" : "").Append(Hash(word.Coverage));
            }
            CacheKey = key.ToString();
        }

        /// <summary>The language actually drawn: English while a chosen language has no saved words.</summary>
        public string Language { get; }
        /// <summary>Changes whenever the drawn words change, so Emby redraws cached posters.</summary>
        public string CacheKey { get; }

        public BadgeWord this[string kind] => words[kind];

        private static BadgeWord Mask(WordBitmap bitmap)
        {
            var coverage = bitmap?.Decode(out _);
            return coverage == null ? null
                : new BadgeWord { Coverage = coverage, Width = bitmap.Width, RightToLeft = bitmap.RightToLeft };
        }

        private static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes), 0, 6).Replace("-", "");
        }
    }
}
