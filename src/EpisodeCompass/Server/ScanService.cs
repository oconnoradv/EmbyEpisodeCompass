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
        /// <summary>Emby's display order for the series; Other when merged library copies disagree.</summary>
        public EpisodeOrder DisplayOrder { get; set; } = EpisodeOrder.Aired;
    }

    public interface ILocalLibrary
    {
        IReadOnlyList<LocalSeries> GetSeries();
        IReadOnlyList<LocalEpisode> GetEpisodes(LocalSeries series);
        /// <summary>Emby's missing-episode placeholders and series status, from Emby's own metadata refreshes.</summary>
        EmbyMetadata GetMetadata(LocalSeries series);
        /// <summary>Sets the TVDB and IMDb IDs of these series items; a null ID is removed.</summary>
        void SetProviderIds(IReadOnlyCollection<string> itemIds, ExternalIds ids);
        /// <summary>
        /// Series and season posters and thumbs that are not JPEG or PNG, identified from their first bytes and never
        /// decoded. Such images are shown without a badge.
        /// </summary>
        IReadOnlyList<ArtworkIssue> GetUnbadgeableArtwork(LocalSeries series);
    }

    public enum JobState { Idle, Running, Completed, Failed, Cancelled }

    /// <summary>What started a scan.</summary>
    public enum ScanTrigger { Manual, Scheduled, Series, LibraryChange }

    public sealed class ScanStatus
    {
        public JobState State { get; set; }
        public string Scope { get; set; }
        /// <summary>Identifies the run; a resumed full scan keeps the ID of the run it continues.</summary>
        public string RunId { get; set; }
        public ScanTrigger Trigger { get; set; }
        public DateTimeOffset? Started { get; set; }
        public DateTimeOffset? Finished { get; set; }
        public int Total { get; set; }
        public int Done { get; set; }
        public string Current { get; set; }
        public string Message { get; set; }
        public int FailureCount { get; set; }
        public List<string> Failures { get; set; } = new List<string>();
    }

    /// <summary>How a scan ended, once its results are saved.</summary>
    public sealed class ScanOutcome
    {
        public string RunId { get; set; }
        public ScanTrigger Trigger { get; set; }
        public bool FullScan { get; set; }
        public JobState State { get; set; }
        public int Total { get; set; }
        public int Done { get; set; }
        public int Failed { get; set; }
        /// <summary>Series in this scan that could not be matched or checked.</summary>
        public int Unknown { get; set; }
        /// <summary>Series in this scan that are missing aired episodes.</summary>
        public int Missing { get; set; }
        public string Message { get; set; }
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
        private readonly IgnoreList ignored;
        private readonly EpisodeListPins pins;
        private readonly AcceptedGaps accepted;
        private readonly SeriesSources sources;
        private readonly object sync = new object();
        private ScanStatus status = new ScanStatus();
        private CancellationTokenSource running;
        private bool disposed;

        public ScanService(ILocalLibrary library, SettingsStore settings, ResultStore results, TvMazeClient tvMaze,
            Func<Settings, SonarrClient> sonarrFactory, Func<DateTimeOffset> clock, Action<string> log,
            Action<string> note = null, TvMazeIds chosen = null, IgnoreList ignored = null, EpisodeListPins pins = null,
            AcceptedGaps accepted = null, SeriesSources sources = null)
        {
            this.note = note ?? (message => { });
            this.chosen = chosen;
            this.ignored = ignored;
            this.pins = pins;
            this.accepted = accepted;
            this.sources = sources;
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

        /// <summary>Raised once when a scan ends, after its results are saved. Handlers must not throw.</summary>
        public event Action<ScanOutcome> Finished;

        public ScanStatus Status
        {
            get
            {
                lock (sync)
                {
                    return new ScanStatus
                    {
                        State = status.State, Scope = status.Scope, RunId = status.RunId, Trigger = status.Trigger,
                        Started = status.Started, Finished = status.Finished,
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
        public Task TryStart(string itemId, bool forceRefresh, CancellationToken external, IProgress<double> progress = null,
            ScanTrigger? trigger = null) =>
            Start(itemId == null ? null : new[] { itemId }, forceRefresh, external, progress,
                trigger ?? (itemId == null ? ScanTrigger.Manual : ScanTrigger.Series));

        /// <summary>Scans the series containing any of the items. Returns null when a scan is already running.</summary>
        public Task TryStartSeries(IReadOnlyCollection<string> itemIds, CancellationToken external,
            ScanTrigger trigger = ScanTrigger.LibraryChange) =>
            Start(itemIds, false, external, null, trigger);

        private Task Start(IReadOnlyCollection<string> itemIds, bool forceRefresh, CancellationToken external,
            IProgress<double> progress, ScanTrigger trigger)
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
                    RunId = Guid.NewGuid().ToString("N"),
                    Trigger = trigger,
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
            IReadOnlyList<LocalSeries> targets = new List<LocalSeries>();
            var token = source.Token;
            try
            {
                var options = settings.Read();
                var all = library.GetSeries();
                var eligible = ignored == null ? all : all.Where(s => !ignored.Contains(s)).ToList();
                targets = itemIds == null ? eligible : eligible.Where(s => s.ItemIds.Any(itemIds.Contains)).ToList();
                if (itemIds != null && targets.Count == 0)
                {
                    if (!all.Any(s => s.ItemIds.Any(itemIds.Contains)))
                        throw new InvalidOperationException("That series was not found in Emby.");
                    // Ignored series are left out, also when a library change asks for a refresh.
                    note("Scan skipped: the series is ignored.");
                    return;
                }
                Update(s => s.Total = targets.Count);
                note("Scan started: " + targets.Count + " series, sources " + DescribeSources(options) + ".");
                if (itemIds == null && all.Count > eligible.Count) note(all.Count - eligible.Count + " ignored series skipped.");
                var resumeFrom = itemIds == null ? BeginFullScan(options) : null;

                var forcedSonarr = sources != null && targets.Any(t => sources.Find(t.ItemIds) == EpisodeSource.Sonarr);
                if (options.UsesSonarr && (options.SonarrEnabled || forcedSonarr))
                {
                    // A configured Sonarr that cannot be reached is a failure, never a silent switch to another source.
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
                    results.RetainOnly(eligible.Select(s => s.ItemId));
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
                RaiseFinished(final, itemIds == null, targets);
            }
        }

        private void RaiseFinished(ScanStatus final, bool fullScan, IReadOnlyList<LocalSeries> targets)
        {
            var handler = Finished;
            if (handler == null) return;
            try
            {
                var found = targets.Select(t => results.Find(t.ItemId)).Where(r => r != null).ToList();
                handler(new ScanOutcome
                {
                    RunId = final.RunId, Trigger = final.Trigger, FullScan = fullScan, State = final.State,
                    Total = final.Total, Done = final.Done, Failed = final.FailureCount, Message = final.Message,
                    Unknown = found.Count(r => r.Error == null && r.State == CompletionState.Unknown),
                    Missing = found.Count(r => r.Missing > 0)
                });
            }
            catch (Exception error) { log("Scan notification failed: " + error.GetType().Name); }
        }

        internal static string DescribeSources(Settings options) =>
            string.Join(", then ", options.Sources.Where(s => s != EpisodeSource.Sonarr || options.UsesSonarr).Select(SourceName)) +
            (options.UsesSonarr && !options.SonarrEnabled ? " (Sonarr is set up but turned off)" : "");

        internal static string SourceName(EpisodeSource source) =>
            source == EpisodeSource.Emby ? "Emby metadata" : source == EpisodeSource.Sonarr ? SonarrClient.ProviderName : TvMazeClient.ProviderName;

        /// <summary>
        /// Records that a full scan is under way. Returns the start of a recent unfinished one with the same source
        /// settings, whose successful checks need not be repeated.
        /// </summary>
        private DateTimeOffset? BeginFullScan(Settings options)
        {
            var previous = results.Unfinished;
            var now = clock();
            // Scans saved by earlier versions used the default order.
            var previousSources = previous?.Sources ?? string.Join(",", Settings.DefaultSources);
            if (previous != null && now - previous.Started < ResumeWindow &&
                previous.SonarrUrl == options.SonarrUrl && previous.IncludeSpecials == options.IncludeSpecials &&
                previousSources == options.SourcesKey)
            {
                note("Resuming the unfinished scan; series it already checked are skipped.");
                if (previous.RunId != null) Update(s => s.RunId = previous.RunId);
                return previous.Started;
            }
            results.Unfinished = new UnfinishedScan
            {
                Started = now, SonarrUrl = options.SonarrUrl, IncludeSpecials = options.IncludeSpecials,
                Sources = options.SourcesKey, RunId = Status.RunId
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
            var skipped = new List<string>();
            var found = await FindExpectedAsync(series, options, sonarr, forceRefresh, skipped, token).ConfigureAwait(false);
            var expected = found.Series;
            var unknown = found.Unknown;

            if (expected != null)
            {
                var local = found.Local ?? library.GetEpisodes(series);
                var notes = new List<string>(skipped);
                var previous = results.Find(series.ItemId)?.EpisodeList;
                ListResult choice;
                if (found.Source == EpisodeSource.Emby)
                {
                    // Emby's placeholders already follow the series display order, so there is no other list to choose.
                    choice = new ListResult { Series = expected };
                    expected = WithNote(expected, series.DisplayOrder == EpisodeOrder.Other
                        ? "Library copies of this series use different display orders in Emby." : null);
                    if (found.Note != null) notes.Add(found.Note);
                }
                else
                {
                    choice = await ChooseListAsync(series, expected, local, options, previous, forceRefresh, notes, now, token)
                        .ConfigureAwait(false);
                    expected = WithNote(choice.Series, NumberingNote(series.DisplayOrder, choice.Series));
                }
                var acceptedKeys = new HashSet<string>((accepted?.For(series) ?? new List<EpisodeRef>()).Select(e => e.Key),
                    StringComparer.Ordinal);
                EpisodeComparer.Compare(result, expected, local, options.IncludeSpecials, now, acceptedKeys,
                    choice.Choice?.ListId?.ToString(System.Globalization.CultureInfo.InvariantCulture));
                // An accepted gap that is now in the library no longer needs accepting.
                if (accepted != null && result.AcceptedNowAvailable.Count > 0) accepted.Remove(series, result.AcceptedNowAvailable);
                result.DisplayOrder = series.DisplayOrder;
                result.EpisodeList = choice.Choice;
                // A numbering difference puts results in doubt; notes about which episode lists were checked do not.
                if (expected.NumberingNote != null) result.Attention.Insert(0, expected.NumberingNote);
                result.Notes.AddRange(notes);
                result.UnbadgeableArtwork = CheckArtwork(series);
            }
            else
            {
                result.State = CompletionState.Unknown;
                result.Message = unknown;
                result.Notes.AddRange(skipped);
            }
            result.LastSuccess = now;
            Store(result);
        }

        private const string NoIds = "Emby has no TVDB or IMDb ID for this series; identify it in Emby.";

        private sealed class Found
        {
            public ExpectedSeries Series;
            public EpisodeSource Source;
            /// <summary>Emby's episodes, when they were already read.</summary>
            public IReadOnlyList<LocalEpisode> Local;
            /// <summary>Information about the source to show on the card.</summary>
            public string Note;
            /// <summary>Why no list was found; the series is then Unknown.</summary>
            public string Unknown;
        }

        /// <summary>
        /// Tries the sources in order. A source with nothing for the series passes it on, and <paramref name="skipped"/>
        /// says why; a source that fails throws, so a failure never silently becomes another source's result.
        /// </summary>
        private async Task<Found> FindExpectedAsync(LocalSeries series, Settings options, SonarrClient sonarr,
            bool forceRefresh, List<string> skipped, CancellationToken token)
        {
            var tvMazeId = chosen?.Find(series.ItemIds);
            var forced = sources?.Find(series.ItemIds);
            if (tvMazeId.HasValue)
            {
                // A hand-picked show implies TVmaze, but it does not override a source order with TVmaze turned off.
                if (forced != EpisodeSource.TvMaze && !options.Sources.Contains(EpisodeSource.TvMaze))
                    return new Found
                    {
                        Unknown = "This series is matched by hand to TVmaze show " + tvMazeId +
                            ", but TVmaze is turned off in Source order. Turn TVmaze on, or remove the TVmaze match."
                    };
                var byId = await tvMaze.GetByIdAsync(tvMazeId.Value, forceRefresh, token).ConfigureAwait(false);
                return byId == null
                    ? new Found { Unknown = "TVmaze has no show with the ID you chose, " + tvMazeId + "." }
                    : new Found { Series = byId, Source = EpisodeSource.TvMaze };
            }

            var order = forced.HasValue ? new List<EpisodeSource> { forced.Value } : options.Sources.ToList();
            if (!forced.HasValue && order.Contains(EpisodeSource.Emby) && pins?.Find(series.ItemIds) > 0)
            {
                order.Remove(EpisodeSource.Emby);
                skipped.Add("Emby metadata was skipped because a TVmaze episode list is pinned for this series.");
            }
            try
            {
                foreach (var source in order)
                {
                    if (source == EpisodeSource.Emby)
                    {
                        var emby = FromEmby(series, out var local, out var reason, out var note);
                        if (emby != null) return new Found { Series = emby, Source = source, Local = local, Note = note };
                        skipped.Add(reason);
                        continue;
                    }
                    if (source == EpisodeSource.Sonarr && (!options.UsesSonarr || sonarr == null))
                    {
                        // Sonarr is optional, so the default order says nothing about it until it is set up.
                        if (forced.HasValue) skipped.Add("This series is set to use Sonarr, but Sonarr is not set up.");
                        continue;
                    }
                    if (!series.Ids.Any)
                    {
                        if (!skipped.Contains(NoIds)) skipped.Add(NoIds);
                        continue;
                    }
                    if (source == EpisodeSource.Sonarr)
                    {
                        var fromSonarr = await sonarr.GetAsync(series.Ids, token).ConfigureAwait(false);
                        if (fromSonarr != null) return new Found { Series = fromSonarr, Source = source };
                        skipped.Add("Sonarr does not have this series.");
                    }
                    else
                    {
                        var fromTvMaze = await tvMaze.GetAsync(series.Ids, forceRefresh, token).ConfigureAwait(false);
                        if (fromTvMaze != null) return new Found { Series = fromTvMaze, Source = source };
                        skipped.Add("TVmaze has no show with these IDs.");
                    }
                }
            }
            catch (AmbiguousMatchException error)
            {
                return new Found { Unknown = error.Message };
            }

            string unknown;
            if (skipped.SequenceEqual(new[] { "Sonarr does not have this series.", "TVmaze has no show with these IDs." }))
                unknown = "Neither Sonarr nor TVmaze has a show with these IDs.";
            else if (skipped.Count == 0) unknown = "No episode source is turned on for this series. Check Source order.";
            else unknown = string.Join(" ", skipped);
            skipped.Clear();
            return new Found { Unknown = unknown };
        }

        /// <summary>
        /// Emby's real episodes plus the placeholders Emby created from its metadata provider. Without placeholders the
        /// series may be complete or Emby may never have created them, so Emby's metadata establishes nothing.
        /// </summary>
        private ExpectedSeries FromEmby(LocalSeries series, out IReadOnlyList<LocalEpisode> local, out string reason, out string note)
        {
            local = null;
            note = null;
            reason = null;
            var metadata = library.GetMetadata(series);
            var placeholders = (metadata?.Placeholders ?? new List<ExpectedEpisode>()).Where(p => p.Number.HasValue).ToList();
            if (placeholders.Count == 0)
            {
                reason = "Emby has no missing-episode placeholders for this series, so its metadata cannot show whether episodes are missing.";
                return null;
            }
            local = library.GetEpisodes(series);
            var episodes = new Dictionary<(int Season, int Number), ExpectedEpisode>();
            foreach (var episode in local.Where(e => e.Season.HasValue && e.Number.HasValue))
            {
                var first = episode.Number.Value;
                var last = Math.Min(Math.Max(episode.NumberEnd ?? first, first), first + 50);
                for (var number = first; number <= last; number++)
                    episodes[(episode.Season.Value, number)] = new ExpectedEpisode
                    {
                        Season = episode.Season.Value, Number = number, AirDate = episode.PremiereDate?.UtcDateTime.Date,
                        Title = number == first ? episode.Title : null, IsSpecial = episode.Season == 0
                    };
            }
            foreach (var placeholder in placeholders)
            {
                var key = (placeholder.Season, placeholder.Number.Value);
                if (!episodes.ContainsKey(key)) episodes[key] = placeholder;
            }
            note = metadata.Refreshed.HasValue
                ? "Emby's episode list is as current as its last metadata refresh, " +
                    metadata.Refreshed.Value.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "."
                : "Emby's episode list is as current as its last metadata refresh.";
            return new ExpectedSeries
            {
                Source = metadata.Provider == null ? EmbySourceName : EmbySourceName + " (" + metadata.Provider + ")",
                Status = metadata.Status,
                Order = series.DisplayOrder,
                Episodes = episodes.OrderBy(p => p.Key.Season).ThenBy(p => p.Key.Number).Select(p => p.Value).ToList()
            };
        }

        internal const string EmbySourceName = "Emby";

        // Artwork is only looked at; a problem reading it never fails the scan.
        private List<ArtworkIssue> CheckArtwork(LocalSeries series)
        {
            try
            {
                return library.GetUnbadgeableArtwork(series).ToList();
            }
            catch (Exception error)
            {
                log("Artwork check failed for " + series.Name + ": " + error.GetType().Name);
                return results.Find(series.ItemId)?.UnbadgeableArtwork ?? new List<ArtworkIssue>();
            }
        }

        // Source lists may be shared through the TVmaze cache, so they are copied rather than changed.
        private static ExpectedSeries WithNote(ExpectedSeries s, string note) => new ExpectedSeries
        {
            Source = s.Source, SourceUrl = s.SourceUrl, SonarrSlug = s.SonarrSlug, Status = s.Status, Episodes = s.Episodes,
            TvMazeId = s.TvMazeId, Order = s.Order, NumberingNote = note
        };

        /// <summary>Why Emby's numbers may not follow the chosen list; null when they should.</summary>
        internal static string NumberingNote(EpisodeOrder display, ExpectedSeries expected)
        {
            var source = expected.Source ?? "the source";
            switch (display)
            {
                case EpisodeOrder.Absolute:
                    return "Emby shows this series in absolute order, which " + source +
                        " does not list; files are matched by air date and title where possible.";
                case EpisodeOrder.Other:
                    return "Library copies of this series use different display orders in Emby.";
                case EpisodeOrder.Dvd when expected.Order == EpisodeOrder.Aired:
                    return "Emby shows this series in DVD order, but " + source + " numbers it in aired order.";
                default:
                    return null;
            }
        }

        private sealed class ListResult
        {
            public ExpectedSeries Series;
            public EpisodeListChoice Choice;
        }

        /// <summary>
        /// Checks TVmaze alternate lists only when Emby's display order or the numbering suggests the aired order does
        /// not fit, or when the administrator pinned a list. A pinned list that cannot be read fails the series; an
        /// automatic check that fails keeps the aired order and says so.
        /// </summary>
        private async Task<ListResult> ChooseListAsync(LocalSeries series, ExpectedSeries expected,
            IReadOnlyList<LocalEpisode> local, Settings options, EpisodeListChoice previous, bool forceRefresh,
            List<string> notes, DateTimeOffset now, CancellationToken token)
        {
            var kept = new ListResult { Series = expected };
            var pin = pins?.Find(series.ItemIds);
            var aired = new ListCandidate { Name = expected.Source + " aired order", Series = expected,
                MatchesDisplayOrder = series.DisplayOrder == EpisodeOrder.Aired };
            EpisodeListChooser.Score(aired, local);

            if (pin == EpisodeListPins.Aired)
            {
                kept.Choice = Choice(aired, true, false);
                return kept;
            }
            var pinnedList = pin.HasValue;
            if (!pinnedList)
            {
                if (series.DisplayOrder == EpisodeOrder.Absolute) return kept;
                if (series.DisplayOrder == EpisodeOrder.Aired)
                {
                    // Titles or air dates that disagree with the file numbers also point to another order.
                    var conflicts = aired.Checked >= EpisodeListChooser.MinConfirmed && !EpisodeListChooser.Enough(aired);
                    var trial = new SeriesResult();
                    EpisodeComparer.Compare(trial, expected, local, options.IncludeSpecials, now);
                    if (!conflicts && trial.Unverified == 0 && trial.Attention.Count == 0) return kept;
                }
            }

            var candidates = new List<ListCandidate>();
            var forced = sources?.Find(series.ItemIds);
            var tvMazeOn = forced.HasValue ? forced == EpisodeSource.TvMaze : options.Sources.Contains(EpisodeSource.TvMaze);
            if (!pinnedList && !tvMazeOn)
            {
                notes.Add("TVmaze is turned off for this series, so no alternate episode lists were checked.");
                return kept;
            }
            ExpectedSeries tvAired = expected.TvMazeId.HasValue ? expected : null;
            try
            {
                if (tvAired == null && series.Ids.Any)
                    tvAired = await tvMaze.GetAsync(series.Ids, forceRefresh, token).ConfigureAwait(false);
                if (tvAired?.TvMazeId == null)
                {
                    if (pinnedList) throw new ProviderException(ProviderFailure.BadResponse, TvMazeClient.ProviderName,
                        "the pinned episode list needs a TVmaze show, and none was found for this series.");
                    notes.Add("TVmaze has no show for this series, so no alternate episode lists were checked.");
                    return kept;
                }
                foreach (var list in await tvMaze.GetAlternateListsAsync(tvAired.TvMazeId.Value, forceRefresh, token)
                    .ConfigureAwait(false))
                {
                    var alternate = await tvMaze.GetAlternateSeriesAsync(list, tvAired, forceRefresh, token).ConfigureAwait(false);
                    var candidate = new ListCandidate
                    {
                        ListId = list.Id, Name = list.Name, Series = alternate,
                        MatchesDisplayOrder = list.Dvd && series.DisplayOrder == EpisodeOrder.Dvd
                    };
                    EpisodeListChooser.Score(candidate, local);
                    candidates.Add(candidate);
                }
            }
            catch (AmbiguousMatchException error) when (!pinnedList)
            {
                notes.Add("Alternate episode lists were not checked: " + error.Message);
                return kept;
            }
            catch (ProviderException error) when (!pinnedList)
            {
                notes.Add("Alternate episode lists could not be checked: " + error.Message);
                return kept;
            }

            ListCandidate chosenList, suggestion = null;
            if (pinnedList)
            {
                chosenList = candidates.FirstOrDefault(c => c.ListId == pin.Value);
                if (chosenList == null)
                    throw new ProviderException(ProviderFailure.BadResponse, TvMazeClient.ProviderName,
                        "the pinned alternate episode list " + pin.Value + " no longer exists. Choose another list.");
            }
            else chosenList = EpisodeListChooser.Choose(aired, candidates, out suggestion);

            var choice = Choice(chosenList, pinnedList, !pinnedList && chosenList != aired);
            if (suggestion != null)
            {
                choice.SuggestedListId = suggestion.ListId;
                choice.SuggestedName = suggestion.Name;
                choice.SuggestedConfirmed = suggestion.Confirmed;
                choice.SuggestedChecked = suggestion.Checked;
            }
            if (candidates.Count == 0 && series.DisplayOrder == EpisodeOrder.Dvd)
                notes.Add("TVmaze has no DVD or other alternate list for this show.");
            if (!pinnedList && previous != null && !previous.Pinned && previous.ListId != choice.ListId)
                choice.Change = "Changed from " + previous.Name + " to " + choice.Name + " since the last scan.";
            if (chosenList != aired && expected.Source == SonarrClient.ProviderName)
                notes.Add("Sonarr has no DVD or alternate orders, so this series uses " + chosenList.Name + ".");
            return new ListResult { Series = chosenList.Series, Choice = choice };
        }

        private static EpisodeListChoice Choice(ListCandidate c, bool pinned, bool automatic) => new EpisodeListChoice
        {
            ListId = c.ListId, Name = c.Name, Pinned = pinned, Automatic = automatic, Confirmed = c.Confirmed, Checked = c.Checked
        };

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
            Message = r.Message, LastSuccess = r.LastSuccess, UnbadgeableArtwork = r.UnbadgeableArtwork
        };

        private void Update(Action<ScanStatus> change)
        {
            lock (sync) change(status);
        }
    }
}
