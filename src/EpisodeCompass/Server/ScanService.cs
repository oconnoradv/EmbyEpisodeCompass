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
        public ExternalIds Ids { get; set; }
    }

    public interface ILocalLibrary
    {
        IReadOnlyList<LocalSeries> GetSeries();
        IReadOnlyList<LocalEpisode> GetEpisodes(LocalSeries series);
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

        private readonly ILocalLibrary library;
        private readonly SettingsStore settings;
        private readonly ResultStore results;
        private readonly TvMazeClient tvMaze;
        private readonly Func<Settings, SonarrClient> sonarrFactory;
        private readonly Func<DateTimeOffset> clock;
        private readonly Action<string> log;
        private readonly Action<string> note;
        private readonly object sync = new object();
        private ScanStatus status = new ScanStatus();
        private CancellationTokenSource running;
        private bool disposed;

        public ScanService(ILocalLibrary library, SettingsStore settings, ResultStore results, TvMazeClient tvMaze,
            Func<Settings, SonarrClient> sonarrFactory, Func<DateTimeOffset> clock, Action<string> log,
            Action<string> note = null)
        {
            this.note = note ?? (message => { });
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
        public Task TryStart(string itemId, bool forceRefresh, CancellationToken external, IProgress<double> progress = null)
        {
            CancellationTokenSource source;
            lock (sync)
            {
                if (disposed || running != null) return null;
                source = running = CancellationTokenSource.CreateLinkedTokenSource(external);
                status = new ScanStatus
                {
                    State = JobState.Running,
                    Scope = itemId == null ? "All series" : "One series",
                    Started = clock()
                };
            }
            return Task.Run(() => RunAsync(itemId, forceRefresh, source, progress));
        }

        private async Task RunAsync(string itemId, bool forceRefresh, CancellationTokenSource source, IProgress<double> progress)
        {
            var state = JobState.Completed;
            string message = null;
            SonarrClient sonarr = null;
            var token = source.Token;
            try
            {
                var options = settings.Read();
                var all = library.GetSeries();
                var targets = itemId == null ? all : all.Where(s => s.ItemIds.Contains(itemId)).ToList();
                if (itemId != null && targets.Count == 0)
                    throw new InvalidOperationException("That series was not found in Emby.");
                Update(s => s.Total = targets.Count);
                note("Scan started: " + targets.Count + " series, source " + (options.UsesSonarr ? "Sonarr with TVmaze fallback." : "TVmaze."));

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
                        await ScanSeriesAsync(target, options, sonarr, forceRefresh, token).ConfigureAwait(false);
                        outages = 0;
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

                if (itemId == null)
                {
                    results.RetainOnly(all.Select(s => s.ItemId));
                    results.LastFullScan = clock();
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
            if (!series.Ids.Any) unknown = "Emby has no TVDB or IMDb ID for this series; identify it in Emby.";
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
            string.Join(";", r.Seasons.Select(s => s.Number + ":" + s.Missing + ":" + s.Upcoming)) + "|" + (r.Error != null);

        private static SeriesResult Clone(SeriesResult r) => new SeriesResult
        {
            Source = r.Source, SourceUrl = r.SourceUrl, Airing = r.Airing, State = r.State, Missing = r.Missing,
            Upcoming = r.Upcoming, UnknownDate = r.UnknownDate, Unverified = r.Unverified, Seasons = r.Seasons,
            Message = r.Message, LastSuccess = r.LastSuccess
        };

        private void Update(Action<ScanStatus> change)
        {
            lock (sync) change(status);
        }
    }
}
