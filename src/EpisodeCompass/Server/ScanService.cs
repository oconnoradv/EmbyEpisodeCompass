using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Core;
using EpisodeCompass.Providers;

namespace EpisodeCompass.Server
{
    /// <summary>One TV series as Emby sees it; several library copies with the same external ID are merged.</summary>
    public sealed class LocalSeries
    {
        public string ItemId { get; set; }
        public List<string> ItemIds { get; set; } = new List<string>();
        public string Name { get; set; }
        public ExternalIds Ids { get; set; } = new ExternalIds(null, null);
        /// <summary>Name of the series folder on disk, and the year; used only to suggest missing IDs.</summary>
        public string Folder { get; set; }
        public int? Year { get; set; }
        /// <summary>A TVmaze show chosen by hand; it takes precedence over matching by TVDB or IMDb ID.</summary>
    }

    public interface ILocalLibrary
    {
        IReadOnlyList<LocalSeries> GetSeries();
        IReadOnlyList<LocalEpisode> GetEpisodes(LocalSeries series);
        /// <summary>Sets the TVDB and IMDb IDs of these series items; a null ID is removed.</summary>
        void SetProviderIds(IReadOnlyCollection<string> itemIds, ExternalIds ids);
    }

    public enum JobState { Idle, Running, Completed, Failed, Cancelled }

    public sealed class ScanStatus
    {
        public JobState State { get; set; }
        public string Scope { get; set; }
        public DateTimeOffset? Started { get; set; }
        public DateTimeOffset? Finished { get; set; }
        public int Total { get; set; }
        public int Done { get; set; }
        public string Current { get; set; }
        public string Message { get; set; }
        public int FailureCount { get; set; }
        public List<string> Failures { get; set; } = new List<string>();
    }

    public sealed class ScanService : IDisposable
    {
        private const int MaxListedFailures = 100;
        private const int SaveEvery = 25;
        private const int MaxConsecutiveOutages = 5;
        private static readonly TimeSpan ResumeWindow = TimeSpan.FromHours(6);

        private readonly ILocalLibrary library;
        private readonly SettingsStore settings;
        private readonly ResultStore results;
        private readonly TvMazeClient tvMaze;
        private readonly Func<Settings, SonarrClient> sonarrFactory;
        private readonly Func<DateTimeOffset> clock;
        private readonly Action<string> log;
        private readonly Action<string> note;
        private readonly TvMazeIds chosen;
        private readonly object sync = new object();
        private ScanStatus status = new ScanStatus();
        private CancellationTokenSource running;
        private bool disposed;

        public ScanService(ILocalLibrary library, SettingsStore settings, ResultStore results, TvMazeClient tvMaze,
            Func<Settings, SonarrClient> sonarrFactory, Func<DateTimeOffset> clock, Action<string> log,
            Action<string> note = null, TvMazeIds chosen = null)
        {
            this.note = note ?? (message => { });
            this.chosen = chosen;
            this.library = library;
            this.settings = settings;
            this.results = results;
            this.tvMaze = tvMaze;
            this.sonarrFactory = sonarrFactory;
            this.clock = clock;
            this.log = log;
        }

        /// <summary>Raised for results whose badge content changed.</summary>
        public event Action<SeriesResult> Changed;

        public ScanStatus Status
        {
            get
            {
                lock (sync)
                {
                    return new ScanStatus
                    {
                        State = status.State, Scope = status.Scope, Started = status.Started, Finished = status.Finished,
                        Total = status.Total, Done = status.Done, Current = status.Current, Message = status.Message,
                        FailureCount = status.FailureCount, Failures = status.Failures.ToList()
                    };
                }
            }
        }

        public void Cancel()
        {
            lock (sync) running?.Cancel();
        }

        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                running?.Cancel();
            }
        }

        /// <summary>
        /// Starts a scan of all series, or of the series containing <paramref name="itemId"/>.
        /// Returns null when a scan is already running. <paramref name="forceRefresh"/> bypasses cached source data.
        /// </summary>
        public Task TryStart(string itemId, bool forceRefresh, CancellationToken external, IProgress<double> progress = null) =>
            Start(itemId == null ? null : new[] { itemId }, forceRefresh, external, progress);

        /// <summary>Scans the series containing any of the items. Returns null when a scan is already running.</summary>
        public Task TryStartSeries(IReadOnlyCollection<string> itemIds, CancellationToken external) =>
            Start(itemIds, false, external, null);

        private Task Start(IReadOnlyCollection<string> itemIds, bool forceRefresh, CancellationToken external,
            IProgress<double> progress)
        {
            CancellationTokenSource source;
            lock (sync)
            {
                if (disposed || running != null) return null;
                source = running = CancellationTokenSource.CreateLinkedTokenSource(external);
                status = new ScanStatus
                {
                    State = JobState.Running,
                    Scope = itemIds == null ? "All series" : itemIds.Count == 1 ? "One series" : "Changed series",
                    Started = clock()
                };
            }
            return Task.Run(() => RunAsync(itemIds, forceRefresh, source, progress));
        }

        private async Task RunAsync(IReadOnlyCollection<string> itemIds, bool forceRefresh, CancellationTokenSource source,
            IProgress<double> progress)
        {
            var state = JobState.Completed;
            string message = null;
            SonarrClient sonarr = null;
            var token = source.Token;
            try
            {
                var options = settings.Read();
                var all = library.GetSeries();
                var targets = itemIds == null ? all : all.Where(s => s.ItemIds.Any(itemIds.Contains)).ToList();
                if (itemIds != null && targets.Count == 0)
                    throw new InvalidOperationException("That series was not found in Emby.");
                Update(s => s.Total = targets.Count);
                note("Scan started: " + targets.Count + " series, source " + (options.UsesSonarr ? "Sonarr with TVmaze fallback." : "TVmaze."));
                var resumeFrom = itemIds == null ? BeginFullScan(options) : null;

                if (options.UsesSonarr)
                {
                    // A configured Sonarr that cannot be reached is a failure, never a silent switch to TVmaze.
                    try
                    {
                        sonarr = sonarrFactory(options);
                        await sonarr.LoadSeriesAsync(token).ConfigureAwait(false);
                    }
                    catch (ProviderException error)
                    {
                        foreach (var target in targets) RecordFailure(target, error.Message);
                        throw;
                    }
                }

                var outages = 0;
                foreach (var target in targets)
                {
                    token.ThrowIfCancellationRequested();
                    Update(s => s.Current = target.Name);
                    try
                    {
                        if (!CheckedSince(target, resumeFrom))
                        {
                            await ScanSeriesAsync(target, options, sonarr, forceRefresh, token).ConfigureAwait(false);
                            outages = 0;
                        }
                    }
                    catch (ProviderException error)
                    {
                        RecordFailure(target, error.Message);
                        if (error.Failure == ProviderFailure.Authentication || ++outages >= MaxConsecutiveOutages) throw;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        log("Scan of one series failed: " + error.GetType().Name);
                        RecordFailure(target, "Unexpected " + error.GetType().Name + " while scanning.");
                    }
                    Update(s => s.Done++);
                    var done = Status.Done;
                    progress?.Report(100.0 * done / targets.Count);
                    if (done % SaveEvery == 0) results.Save();
                }

                if (itemIds == null)
                {
                    results.RetainOnly(all.Select(s => s.ItemId));
                    results.LastFullScan = clock();
                    results.Unfinished = null;
                    results.ScannedWith = options.ScanFingerprint;
                }
                var failures = Status.FailureCount;
                if (failures > 0) message = failures + " series could not be refreshed.";
            }
            catch (OperationCanceledException)
            {
                state = JobState.Cancelled;
                message = "Scan cancelled; completed results were kept.";
            }
            catch (ProviderException error)
            {
                state = JobState.Failed;
                message = error.Message;
                log("Scan failed: " + error.Message);
            }
            catch (Exception error)
            {
                state = JobState.Failed;
                message = error is InvalidOperationException || error is System.IO.InvalidDataException
                    ? error.Message : "Unexpected " + error.GetType().Name + " during the scan.";
                log("Scan failed: " + error);
            }
            finally
            {
                sonarr?.Dispose();
                try { results.Save(); }
                catch (Exception error)
                {
                    state = JobState.Failed;
                    message = "Results could not be saved.";
                    log("Saving results failed: " + error.GetType().Name);
                }
                lock (sync)
                {
                    status.State = state;
                    status.Message = message;
                    status.Current = null;
                    status.Finished = clock();
                    running = null;
                }
                var final = Status;
                note("Scan " + state.ToString().ToLowerInvariant() + ": " + final.Done + " of " + final.Total + " done, " +
                    final.FailureCount + " failed.");
                source.Dispose();
            }
        }

        /// <summary>
        /// Records that a full scan is under way. Returns the start of a recent unfinished one with the same source
        /// settings, whose successful checks need not be repeated.
        /// </summary>
        private DateTimeOffset? BeginFullScan(Settings options)
        {
            var previous = results.Unfinished;
            var now = clock();
            if (previous != null && now - previous.Started < ResumeWindow &&
                previous.SonarrUrl == options.SonarrUrl && previous.IncludeSpecials == options.IncludeSpecials)
            {
                note("Resuming the unfinished scan; series it already checked are skipped.");
                return previous.Started;
            }
            results.Unfinished = new UnfinishedScan
            {
                Started = now, SonarrUrl = options.SonarrUrl, IncludeSpecials = options.IncludeSpecials
            };
            results.Save();
            return null;
        }

        private bool CheckedSince(LocalSeries series, DateTimeOffset? since)
        {
            if (since == null) return false;
            var result = results.Find(series.ItemId);
            // Failed and unmatched series are always retried.
            return result != null && result.Error == null && result.State != CompletionState.Unknown &&
                result.LastSuccess >= since && new HashSet<string>(result.ItemIds).SetEquals(series.ItemIds);
        }

        private async Task ScanSeriesAsync(LocalSeries series, Settings options, SonarrClient sonarr,
            bool forceRefresh, CancellationToken token)
        {
            var now = clock();
            var result = new SeriesResult
            {
                ItemId = series.ItemId, ItemIds = series.ItemIds, Name = series.Name, LastAttempt = now
            };
            ExpectedSeries expected = null;
            string unknown = null;
            var tvMazeId = chosen?.Find(series.ItemIds);
            if (tvMazeId.HasValue)
            {
                expected = await tvMaze.GetByIdAsync(tvMazeId.Value, forceRefresh, token).ConfigureAwait(false);
                if (expected == null) unknown = "TVmaze has no show with the ID you chose, " + tvMazeId + ".";
            }
            else if (!series.Ids.Any) unknown = "Emby has no TVDB or IMDb ID for this series; identify it in Emby.";
            else
            {
                try
                {
                    if (sonarr != null) expected = await sonarr.GetAsync(series.Ids, token).ConfigureAwait(false);
                    if (expected == null)
                        expected = await tvMaze.GetAsync(series.Ids, forceRefresh, token).ConfigureAwait(false);
                    if (expected == null)
                        unknown = sonarr == null ? "TVmaze has no show with these IDs." : "Neither Sonarr nor TVmaze has a show with these IDs.";
                }
                catch (AmbiguousMatchException error) { unknown = error.Message; }
            }

            if (expected != null)
                EpisodeComparer.Compare(result, expected, library.GetEpisodes(series), options.IncludeSpecials, now);
            else
            {
                result.State = CompletionState.Unknown;
                result.Message = unknown;
            }
            result.LastSuccess = now;
            Store(result);
        }

        private void RecordFailure(LocalSeries series, string error)
        {
            var previous = results.Find(series.ItemId);
            var result = previous == null
                ? new SeriesResult { State = CompletionState.Unknown }
                : Clone(previous);
            result.ItemId = series.ItemId;
            result.ItemIds = series.ItemIds;
            result.Name = series.Name;
            result.LastAttempt = clock();
            result.Error = error;
            Store(result);
            // Only the first of a run of identical failures is noted, so an outage cannot push everything else out.
            if (!Status.Failures.Any(f => f.EndsWith(": " + error, StringComparison.Ordinal))) note("Series refresh failed: " + error);
            Update(s =>
            {
                s.FailureCount++;
                if (s.Failures.Count < MaxListedFailures) s.Failures.Add(series.Name + ": " + error);
            });
        }

        private void Store(SeriesResult result)
        {
            var previous = results.Find(result.ItemId);
            var changed = BadgeKey(previous) != BadgeKey(result);
            results.Put(result);
            if (!changed) return;
            try { Changed?.Invoke(result); }
            catch (Exception error) { log("Artwork refresh notification failed: " + error.GetType().Name); }
        }

        private static string BadgeKey(SeriesResult r) => r == null ? "" :
            string.Join(";", r.Seasons.Select(s => s.Number + ":" + s.Missing + ":" + s.Upcoming)) + "|" + r.Airing + "|" + (r.Error != null);

        private static SeriesResult Clone(SeriesResult r) => new SeriesResult
        {
            Source = r.Source, SourceUrl = r.SourceUrl, SonarrSlug = r.SonarrSlug, Airing = r.Airing, State = r.State, Missing = r.Missing,
            Upcoming = r.Upcoming, UnknownDate = r.UnknownDate, Unverified = r.Unverified, Seasons = r.Seasons,
            Message = r.Message, LastSuccess = r.LastSuccess
        };

        private void Update(Action<ScanStatus> change)
        {
            lock (sync) change(status);
        }
    }
}
