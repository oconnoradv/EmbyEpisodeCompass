using System;
using System.Collections.Generic;
using System.Linq;
using EpisodeCompass.Server;

namespace EpisodeCompass.Badges
{
    /// <summary>Browser-drawn badge words: those of the saved badge language, and the administrator's overrides.</summary>
    public sealed class BadgeWordStore
    {
        private sealed class Document
        {
            public string RenderedLanguage { get; set; }
            public Dictionary<string, WordBitmap> Rendered { get; set; } = new Dictionary<string, WordBitmap>();
            public Dictionary<string, WordBitmap> Overrides { get; set; } = new Dictionary<string, WordBitmap>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private Document document;
        private BadgeWordSet current;
        private string currentLanguage;

        public BadgeWordStore(string path) { this.path = path; }

        /// <summary>The words for the saved badge language.</summary>
        public BadgeWordSet For(string language)
        {
            lock (sync)
            {
                if (current == null || currentLanguage != language)
                {
                    var saved = Load();
                    current = new BadgeWordSet(language, saved.RenderedLanguage, saved.Rendered, saved.Overrides);
                    currentLanguage = language;
                }
                return current;
            }
        }

        /// <summary>A word set that is not saved: saved words with the given changes, for the settings preview.</summary>
        public BadgeWordSet Preview(string language, IDictionary<string, WordBitmap> rendered,
            IDictionary<string, WordBitmap> overrides, IEnumerable<string> cleared)
        {
            lock (sync)
            {
                var saved = Load();
                var merged = new Dictionary<string, WordBitmap>(saved.Overrides);
                foreach (var kind in cleared ?? Enumerable.Empty<string>()) merged.Remove(kind);
                foreach (var pair in overrides ?? new Dictionary<string, WordBitmap>())
                    if (BadgeLanguages.Kinds.Contains(pair.Key) && pair.Value != null) merged[pair.Key] = pair.Value;
                return rendered != null
                    ? new BadgeWordSet(language, language, rendered, merged)
                    : new BadgeWordSet(language, saved.RenderedLanguage, saved.Rendered, merged);
            }
        }

        /// <summary>The text each override shows, by kind.</summary>
        public Dictionary<string, string> OverrideTexts()
        {
            lock (sync) return Load().Overrides.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value.Text);
        }

        /// <summary>Kinds whose override is saved but unusable, so the built-in word is drawn instead.</summary>
        public List<string> InvalidOverrides()
        {
            lock (sync) return Load().Overrides.Where(p => p.Value?.Decode(out _) == null).Select(p => p.Key).ToList();
        }

        public string RenderedLanguage
        {
            get { lock (sync) return Load().RenderedLanguage; }
        }

        /// <summary>Saves all four words of a language; throws with a reason when any is unusable.</summary>
        public void SetRendered(string language, IDictionary<string, WordBitmap> words)
        {
            foreach (var kind in BadgeLanguages.Kinds)
            {
                if (words == null || !words.TryGetValue(kind, out var word) || word == null)
                    throw new ArgumentException("The " + kind + " word was not drawn.");
                if (word.Decode(out var problem) == null) throw new ArgumentException("The " + kind + " word: " + problem);
            }
            Change(d =>
            {
                d.RenderedLanguage = language;
                d.Rendered = BadgeLanguages.Kinds.ToDictionary(k => k, k => words[k]);
            });
        }

        /// <summary>Saves or, with null, clears one override; throws with a reason when it is unusable.</summary>
        public void SetOverride(string kind, WordBitmap word)
        {
            if (!BadgeLanguages.Kinds.Contains(kind)) throw new ArgumentException("Unknown badge word.");
            if (word != null && word.Decode(out var problem) == null) throw new ArgumentException(problem);
            Change(d =>
            {
                if (word == null) d.Overrides.Remove(kind);
                else d.Overrides[kind] = word;
            });
        }

        // Memory changes only once the file is saved.
        private void Change(Action<Document> change)
        {
            lock (sync)
            {
                var saved = Load();
                var next = new Document
                {
                    RenderedLanguage = saved.RenderedLanguage,
                    Rendered = new Dictionary<string, WordBitmap>(saved.Rendered),
                    Overrides = new Dictionary<string, WordBitmap>(saved.Overrides)
                };
                change(next);
                JsonFile.Write(path, next);
                document = next;
                current = null;
            }
        }

        private Document Load()
        {
            if (document != null) return document;
            // Unreadable words are dropped: badges fall back to the built-in English or German lettering.
            document = JsonFile.Read<Document>(path) ?? new Document();
            if (document.Rendered == null) document.Rendered = new Dictionary<string, WordBitmap>();
            if (document.Overrides == null) document.Overrides = new Dictionary<string, WordBitmap>();
            return document;
        }
    }
}
