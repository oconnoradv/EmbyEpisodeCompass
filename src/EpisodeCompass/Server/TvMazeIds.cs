using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// TVmaze shows an administrator chose by hand. Kept by the plugin, not in Emby's metadata, and apart from
    /// scan results, which can be discarded and rebuilt.
    /// </summary>
    public sealed class TvMazeIds
    {
        private sealed class Document
        {
            public Dictionary<string, int> Shows { get; set; } = new Dictionary<string, int>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private Dictionary<string, int> shows;

        public TvMazeIds(string path) { this.path = path; }

        /// <summary>The chosen show for any library copy of a series, or null.</summary>
        public int? Find(IEnumerable<string> itemIds)
        {
            lock (sync)
            {
                foreach (var id in itemIds)
                    if (Load().TryGetValue(id, out var show)) return show;
                return null;
            }
        }

        /// <summary>A null show removes the choice.</summary>
        public void Set(IReadOnlyCollection<string> itemIds, int? show)
        {
            lock (sync)
            {
                var all = Load();
                var changed = false;
                foreach (var id in itemIds)
                    if (show.HasValue)
                    {
                        all[id] = show.Value;
                        changed = true;
                    }
                    else changed |= all.Remove(id);
                if (changed)
                    JsonFile.Write(path, new Document { Shows = all.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value) });
            }
        }

        private Dictionary<string, int> Load() =>
            shows ?? (shows = JsonFile.Read<Document>(path)?.Shows ?? new Dictionary<string, int>());
    }
}
