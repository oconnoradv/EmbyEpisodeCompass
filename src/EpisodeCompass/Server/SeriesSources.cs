using System.Collections.Generic;
using System.Linq;
using EpisodeCompass.Core;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Series an administrator set to one episode source instead of the source order. A series matched by hand to a
    /// TVmaze show uses TVmaze and is not listed here.
    /// </summary>
    public sealed class SeriesSources
    {
        private sealed class Document
        {
            public Dictionary<string, EpisodeSource> Sources { get; set; } = new Dictionary<string, EpisodeSource>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private Dictionary<string, EpisodeSource> sources;

        public SeriesSources(string path) { this.path = path; }

        /// <summary>The forced source for any library copy of a series, or null to follow the source order.</summary>
        public EpisodeSource? Find(IEnumerable<string> itemIds)
        {
            lock (sync)
            {
                foreach (var id in itemIds)
                    if (Load().TryGetValue(id, out var source)) return source;
                return null;
            }
        }

        /// <summary>A null source follows the source order again.</summary>
        public void Set(IReadOnlyCollection<string> itemIds, EpisodeSource? source)
        {
            lock (sync)
            {
                var all = Load();
                var changed = false;
                foreach (var id in itemIds)
                    if (source.HasValue)
                    {
                        changed |= !all.TryGetValue(id, out var old) || old != source.Value;
                        all[id] = source.Value;
                    }
                    else changed |= all.Remove(id);
                if (changed)
                    JsonFile.Write(path, new Document { Sources = all.OrderBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value) });
            }
        }

        private Dictionary<string, EpisodeSource> Load() =>
            sources ?? (sources = JsonFile.Read<Document>(path)?.Sources ?? new Dictionary<string, EpisodeSource>());
    }
}
