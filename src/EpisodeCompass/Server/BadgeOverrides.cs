using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Series and season posters whose missing/upcoming badges an administrator has turned off. Kept apart from scan
    /// results, which can be discarded and rebuilt.
    /// </summary>
    public sealed class BadgeOverrides
    {
        private sealed class Document
        {
            public List<string> Hidden { get; set; } = new List<string>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private HashSet<string> hidden;

        public BadgeOverrides(string path) { this.path = path; }

        /// <summary>A null season means the series poster. Any library copy of the series matches.</summary>
        public bool IsHidden(IEnumerable<string> itemIds, int? season)
        {
            lock (sync) return itemIds.Any(id => Load().Contains(Key(id, season)));
        }

        public void Set(IReadOnlyList<string> itemIds, int? season, bool hide)
        {
            lock (sync)
            {
                var keys = Load();
                foreach (var id in itemIds)
                    if (hide) keys.Add(Key(id, season));
                    else keys.Remove(Key(id, season));
                JsonFile.Write(path, new Document { Hidden = keys.OrderBy(k => k).ToList() });
            }
        }

        private static string Key(string itemId, int? season) => season.HasValue ? itemId + ":" + season.Value : itemId;

        private HashSet<string> Load() =>
            hidden ?? (hidden = new HashSet<string>(JsonFile.Read<Document>(path)?.Hidden ?? new List<string>()));
    }
}
