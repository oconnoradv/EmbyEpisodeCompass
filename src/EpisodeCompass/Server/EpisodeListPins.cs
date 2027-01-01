using System.Collections.Generic;
using System.Linq;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// TVmaze episode lists an administrator pinned per series, overriding the automatic choice. Zero pins the aired
    /// order. Kept apart from scan results, which can be discarded and rebuilt.
    /// </summary>
    public sealed class EpisodeListPins
    {
        public const int Aired = 0;

        private sealed class Document
        {
            public Dictionary<string, int> Lists { get; set; } = new Dictionary<string, int>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private Dictionary<string, int> lists;

        public EpisodeListPins(string path) { this.path = path; }

        /// <summary>The pinned list for any library copy of a series; null when the choice is automatic.</summary>
        public int? Find(IEnumerable<string> itemIds)
        {
            lock (sync)
            {
                foreach (var id in itemIds)
                    if (Load().TryGetValue(id, out var list)) return list;
                return null;
            }
        }

        /// <summary>A null list returns the series to the automatic choice. Memory changes only once the file is saved.</summary>
        public void Set(IReadOnlyCollection<string> itemIds, int? list)
        {
            lock (sync)
            {
                var next = new Dictionary<string, int>(Load());
                foreach (var id in itemIds)
                    if (list.HasValue) next[id] = list.Value;
                    else next.Remove(id);
                JsonFile.Write(path, new Document { Lists = next.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value) });
                lists = next;
            }
        }

        private Dictionary<string, int> Load() =>
            lists ?? (lists = JsonFile.Read<Document>(path)?.Lists ?? new Dictionary<string, int>());
    }
}
