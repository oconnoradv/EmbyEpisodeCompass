using System;
using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Series an administrator has excluded from scans and badges. Stored by Emby item ID and by TVDB/IMDb ID, so the
    /// exclusion survives a library re-import and also covers copies in other libraries that share an external ID.
    /// Based on the ignore list contributed with the 0.2.9 patch set.
    /// </summary>
    public sealed class IgnoreList
    {
        private sealed class Document
        {
            public List<string> Keys { get; set; } = new List<string>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private HashSet<string> keys;

        public IgnoreList(string path) { this.path = path; }

        public bool Contains(LocalSeries series)
        {
            lock (sync)
            {
                var set = Load();
                return Keys(series).Any(set.Contains);
            }
        }

        /// <summary>Checks library item IDs, for callers that only have the IDs from a stored result.</summary>
        public bool ContainsIds(IEnumerable<string> itemIds)
        {
            lock (sync)
            {
                var set = Load();
                return itemIds.Any(id => id != null && set.Contains("item:" + id));
            }
        }

        /// <summary>The in-memory list changes only after the file has been saved.</summary>
        public void Set(LocalSeries series, bool ignored)
        {
            lock (sync)
            {
                var next = new HashSet<string>(Load(), StringComparer.Ordinal);
                foreach (var key in Keys(series))
                {
                    if (ignored) next.Add(key);
                    else next.Remove(key);
                }
                JsonFile.Write(path, new Document { Keys = next.OrderBy(k => k, StringComparer.Ordinal).ToList() });
                keys = next;
            }
        }

        /// <summary>Emby item IDs and TVDB/IMDb IDs of a series; shared with <see cref="AcceptedGaps"/>.</summary>
        internal static IEnumerable<string> Keys(LocalSeries series)
        {
            yield return "item:" + series.ItemId;
            foreach (var id in series.ItemIds)
                if (id != null) yield return "item:" + id;
            if (series.Ids?.Tvdb.HasValue == true) yield return "tvdb:" + series.Ids.Tvdb.Value;
            if (series.Ids?.Imdb != null) yield return "imdb:" + series.Ids.Imdb;
        }

        private HashSet<string> Load() =>
            keys ?? (keys = new HashSet<string>(JsonFile.Read<Document>(path)?.Keys ?? new List<string>(),
                StringComparer.Ordinal));
    }
}
