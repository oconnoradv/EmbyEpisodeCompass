using System;
using System.Collections.Generic;
using System.Linq;
using EpisodeCompass.Core;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Missing episodes an administrator accepted as known gaps. Each entry keeps the series keys of the ignore list
    /// (Emby item IDs and TVDB/IMDb IDs), so acceptance survives a library re-import and restarts.
    /// </summary>
    public sealed class AcceptedGaps
    {
        private sealed class Entry
        {
            public List<string> Series { get; set; } = new List<string>();
            public EpisodeRef Episode { get; set; }
        }

        private sealed class Document
        {
            public List<Entry> Entries { get; set; } = new List<Entry>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private List<Entry> entries;

        public AcceptedGaps(string path) { this.path = path; }

        /// <summary>Accepted episodes of a series, found through any of its keys.</summary>
        public List<EpisodeRef> For(LocalSeries local)
        {
            lock (sync)
            {
                var keys = new HashSet<string>(IgnoreList.Keys(local), StringComparer.Ordinal);
                return Load().Where(e => e.Series.Any(keys.Contains)).Select(e => e.Episode)
                    .GroupBy(e => e.Key, StringComparer.Ordinal).Select(g => g.First())
                    .OrderBy(e => e.Season).ThenBy(e => e.Number).ToList();
            }
        }

        /// <summary>Adds episodes. The in-memory list changes only after the file has been saved.</summary>
        public void Accept(LocalSeries local, IEnumerable<EpisodeRef> episodes)
        {
            lock (sync)
            {
                var keys = IgnoreList.Keys(local).Distinct(StringComparer.Ordinal).ToList();
                var added = episodes.Where(e => !string.IsNullOrEmpty(e?.Key))
                    .GroupBy(e => e.Key, StringComparer.Ordinal).Select(g => g.First()).ToList();
                var next = Load().Where(e => !(e.Series.Any(keys.Contains) && added.Any(a => a.Key == e.Episode.Key))).ToList();
                next.AddRange(added.Select(a => new Entry { Series = keys, Episode = a }));
                Save(next);
            }
        }

        /// <summary>Removes the given episode keys, or every accepted episode when <paramref name="episodeKeys"/> is null.</summary>
        public void Remove(LocalSeries local, ICollection<string> episodeKeys)
        {
            lock (sync)
            {
                var keys = new HashSet<string>(IgnoreList.Keys(local), StringComparer.Ordinal);
                Save(Load().Where(e => !(e.Series.Any(keys.Contains) &&
                    (episodeKeys == null || episodeKeys.Contains(e.Episode.Key)))).ToList());
            }
        }

        private void Save(List<Entry> next)
        {
            JsonFile.Write(path, new Document { Entries = next });
            entries = next;
        }

        private List<Entry> Load() =>
            entries ?? (entries = (JsonFile.Read<Document>(path)?.Entries ?? new List<Entry>())
                .Where(e => e?.Episode?.Key != null && e.Series != null).ToList());
    }
}