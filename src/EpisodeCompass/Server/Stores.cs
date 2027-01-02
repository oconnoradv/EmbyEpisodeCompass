using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using EpisodeCompass.Core;

namespace EpisodeCompass.Server
{
    public sealed class Settings
    {
        public string SonarrUrl { get; set; } = "";
        public string SonarrApiKey { get; set; } = "";
        public bool IncludeSpecials { get; set; }
        public bool ShowMissingBadges { get; set; } = true;
        public bool ShowUpcomingBadges { get; set; } = true;
        /// <summary>Series posters count only the current season; season posters are unaffected.</summary>
        public bool SeriesBadgeCurrentSeasonOnly { get; set; }
        public bool ShowContinuingBadge { get; set; } = true;
        public bool ShowEndedBadge { get; set; }
        /// <summary>
        /// Badge word language for every user, because badges are drawn into shared cached artwork. Null until an
        /// administrator saves it; badges are English until then.
        /// </summary>
        public string BadgeLanguage { get; set; }
        /// <summary>
        /// The episode sources to try, in order; a source that is left out is turned off. Null uses
        /// <see cref="DefaultSources"/>. A series moves to the next source only when the earlier one has nothing for it.
        /// </summary>
        public List<EpisodeSource> SourceOrder { get; set; }
        /// <summary>Notify through Emby when a full scan (scheduled or started on the plugin page) ends.</summary>
        public bool NotifyFullScans { get; set; } = true;
        /// <summary>Also notify for single-series scans and the automatic refreshes after episode files change.</summary>
        public bool NotifySeriesScans { get; set; }
        /// <summary>
        /// Raise this when a setting is added, and mark its field with the same data-since value,
        /// so administrators are prompted to review it.
        /// </summary>
        public const int CurrentRevision = 5;

        /// <summary>
        /// Emby metadata stays off until its missing-episode placeholders are confirmed reliable on live Emby 4.9 and
        /// 4.11 servers; administrators can turn it on and move it first under Source order.
        /// </summary>
        public static readonly IReadOnlyList<EpisodeSource> DefaultSources = new[] { EpisodeSource.Sonarr, EpisodeSource.TvMaze };

        /// <summary>The settings revision an administrator last saved; 0 if never saved.</summary>
        public int ReviewedRevision { get; set; }

        /// <summary>Sonarr has an address; whether scans use it also depends on <see cref="Sources"/>.</summary>
        public bool UsesSonarr => !string.IsNullOrWhiteSpace(SonarrUrl);

        /// <summary>The sources to try, in order, without repeats.</summary>
        public IReadOnlyList<EpisodeSource> Sources =>
            (SourceOrder == null || SourceOrder.Count == 0 ? DefaultSources : SourceOrder).Distinct().ToList();

        /// <summary>Sonarr is set up and turned on in the source order.</summary>
        public bool SonarrEnabled => UsesSonarr && Sources.Contains(EpisodeSource.Sonarr);

        internal string SourcesKey => string.Join(",", Sources);

        /// <summary>
        /// The settings that change scan results. Changing any of them asks for a new full scan, so add new ones here.
        /// The default source order adds nothing, so results from earlier versions stay current.
        /// </summary>
        internal string ScanFingerprint => (SonarrUrl ?? "").TrimEnd('/') + "|" + IncludeSpecials +
            (Sources.SequenceEqual(DefaultSources) ? "" : "|" + SourcesKey);

        internal Settings WithApiKey(string key)
        {
            var copy = (Settings)MemberwiseClone();
            copy.SonarrApiKey = key;
            return copy;
        }
    }

    internal static class JsonFile
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            Converters = { new JsonStringEnumConverter() }
        };

        public static T Read<T>(string path) where T : class, new()
        {
            if (!File.Exists(path)) return new T();
            try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T(); }
            catch (JsonException) { return null; }
        }

        public static void Write<T>(string path, T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }

    /// <summary>Settings live outside Emby's plugin configuration so the API key is never sent to a browser.</summary>
    public sealed class SettingsStore
    {
        private readonly string path;
        private readonly object sync = new object();
        private readonly SecretProtector protector;

        public SettingsStore(string path, string keyPath)
        {
            this.path = path;
            protector = new SecretProtector(keyPath);
        }

        private Settings cached;

        /// <summary>Treat the returned instance as read-only; use <see cref="Write"/> with a new one to change settings.</summary>
        public Settings Read()
        {
            lock (sync) return cached ?? (cached = Load());
        }

        public void Write(Settings settings)
        {
            lock (sync)
            {
                Persist(settings);
                cached = settings;
            }
        }

        private Settings Load()
        {
            var stored = JsonFile.Read<Settings>(path) ??
                throw new InvalidDataException("The EpisodeCompass settings file is unreadable. Save the settings again.");
            var key = stored.SonarrApiKey;
            if (string.IsNullOrEmpty(key)) return stored;
            // An unreadable key is treated as not saved, so the admin page asks for it again.
            if (SecretProtector.IsProtected(key)) return stored.WithApiKey(protector.Unprotect(key) ?? "");

            try { Persist(stored); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Encrypting an older plain text key is retried after the next restart.
            }
            return stored;
        }

        private void Persist(Settings settings) => JsonFile.Write(path, string.IsNullOrEmpty(settings.SonarrApiKey)
            ? settings : settings.WithApiKey(protector.Protect(settings.SonarrApiKey)));
    }

    /// <summary>A full scan that has not completed, so the next one can skip what it already checked.</summary>
    public sealed class UnfinishedScan
    {
        public DateTimeOffset Started { get; set; }
        public string SonarrUrl { get; set; }
        public bool IncludeSpecials { get; set; }
        /// <summary>The source order the scan used; null for scans saved by earlier versions (the default order).</summary>
        public string Sources { get; set; }
        /// <summary>Identifies the run across a restart, so it is reported once; null for earlier versions.</summary>
        public string RunId { get; set; }
    }

    /// <summary>Cached scan results, keyed by the primary Emby series item ID.</summary>
    public sealed class ResultStore
    {
        private sealed class Document
        {
            public DateTimeOffset? LastFullScan { get; set; }
            public UnfinishedScan Unfinished { get; set; }
            public string ScannedWith { get; set; }
            public List<SeriesResult> Series { get; set; } = new List<SeriesResult>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private Dictionary<string, SeriesResult> byId;
        private Dictionary<string, SeriesResult> byItem;
        private DateTimeOffset? lastFullScan;
        private UnfinishedScan unfinished;
        private string scannedWith;

        public ResultStore(string path) { this.path = path; }

        /// <summary>The <see cref="Settings.ScanFingerprint"/> of the last completed full scan.</summary>
        public string ScannedWith
        {
            get { lock (sync) { Load(); return scannedWith; } }
            set { lock (sync) { Load(); scannedWith = value; } }
        }

        public bool ScanNeeded(Settings settings)
        {
            lock (sync)
            {
                Load();
                return lastFullScan == null || (scannedWith != null && scannedWith != settings.ScanFingerprint);
            }
        }

        public void NoteSettingsChange(Settings before, Settings after)
        {
            lock (sync)
            {
                var all = Load();
                if (lastFullScan == null) return;
                // Results saved by an earlier version do not record their settings; they were the ones being replaced.
                if (scannedWith == null) scannedWith = before.ScanFingerprint;
                // A replaced key leaves the fingerprint unchanged, so ask for a scan if any refresh had failed.
                if (after.UsesSonarr && before.SonarrApiKey != after.SonarrApiKey && all.Values.Any(r => r.Error != null))
                    scannedWith = "";
                Save();
            }
        }

        /// <summary>When a scan of all series last completed; kept across restarts.</summary>
        public DateTimeOffset? LastFullScan
        {
            get { lock (sync) { Load(); return lastFullScan; } }
            set { lock (sync) { Load(); lastFullScan = value; } }
        }

        public UnfinishedScan Unfinished
        {
            get { lock (sync) { Load(); return unfinished; } }
            set { lock (sync) { Load(); unfinished = value; } }
        }

        public IReadOnlyList<SeriesResult> All()
        {
            lock (sync) return Load().Values.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Finds the result covering an Emby series item, including other library copies of the series.</summary>
        public SeriesResult Find(string itemId)
        {
            lock (sync)
            {
                Load();
                return itemId != null && byItem.TryGetValue(itemId, out var result) ? result : null;
            }
        }

        public void Put(SeriesResult result)
        {
            lock (sync)
            {
                var all = Load();
                foreach (var stale in result.ItemIds.Where(all.ContainsKey).Where(i => i != result.ItemId).ToList())
                    all.Remove(stale);
                all[result.ItemId] = result;
                Index();
            }
        }

        /// <summary>Drops the result covering any of these library items.</summary>
        public void Remove(IEnumerable<string> itemIds)
        {
            lock (sync)
            {
                var all = Load();
                foreach (var id in itemIds.Where(i => i != null && byItem.ContainsKey(i)).Select(i => byItem[i].ItemId).Distinct().ToList())
                    all.Remove(id);
                Index();
            }
        }

        public void RetainOnly(IEnumerable<string> ids)
        {
            var keep = new HashSet<string>(ids);
            lock (sync)
            {
                var all = Load();
                foreach (var id in all.Keys.Where(k => !keep.Contains(k)).ToList()) all.Remove(id);
                Index();
            }
        }

        public void Save()
        {
            lock (sync)
            {
                var all = Load();
                JsonFile.Write(path, new Document
                {
                    LastFullScan = lastFullScan, Unfinished = unfinished, ScannedWith = scannedWith, Series = all.Values.ToList()
                });
            }
        }

        private Dictionary<string, SeriesResult> Load()
        {
            if (byId != null) return byId;
            // Results are a rebuildable cache, so an unreadable file is simply discarded.
            var document = JsonFile.Read<Document>(path) ?? new Document();
            lastFullScan = document.LastFullScan;
            unfinished = document.Unfinished;
            scannedWith = document.ScannedWith;
            byId = document.Series.Where(s => s.ItemId != null).GroupBy(s => s.ItemId).ToDictionary(g => g.Key, g => g.Last());
            Index();
            return byId;
        }

        private void Index()
        {
            byItem = new Dictionary<string, SeriesResult>();
            foreach (var result in byId.Values)
                foreach (var item in result.ItemIds.Concat(new[] { result.ItemId }))
                    byItem[item] = result;
        }
    }
}
