using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Tasks;

namespace EpisodeCompass.Server
{
    public class ScanTask : IScheduledTask
    {
        public string Name => "Scan TV series availability";
        public string Key => "EpisodeCompassScan";
        public string Description => "Compares each series with the episode sources (Emby metadata, Sonarr or TVmaze) and records missing and upcoming episodes.";
        public string Category => "EpisodeCompass";

        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var plugin = Plugin.Instance;
            if (plugin == null) return;
            var job = plugin.Scans.TryStart(null, false, cancellationToken, progress, ScanTrigger.Scheduled);
            if (job == null)
            {
                plugin.Logger.Info("A scan is already running; skipping the scheduled scan.");
                return;
            }
            await job.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var status = plugin.Scans.Status;
            if (status.State == JobState.Failed) throw new InvalidOperationException(status.Message);
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
        {
            new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerDaily, TimeOfDayTicks = TimeSpan.FromHours(3).Ticks }
        };
    }

    /// <summary>Refreshes a scanned series shortly after its episode files change, so notices do not go stale.</summary>
    public class LibraryChangeListener : IServerEntryPoint
    {
        private static readonly TimeSpan Debounce = TimeSpan.FromMinutes(2);

        private readonly ILibraryManager libraryManager;
        private readonly HashSet<string> pending = new HashSet<string>();
        private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
        private Timer timer;

        public LibraryChangeListener(ILibraryManager libraryManager) { this.libraryManager = libraryManager; }

        public void Run()
        {
            timer = new Timer(_ => Task.Run(Flush), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            libraryManager.ItemAdded += OnChanged;
            libraryManager.ItemRemoved += OnChanged;
        }

        public void Dispose()
        {
            libraryManager.ItemAdded -= OnChanged;
            libraryManager.ItemRemoved -= OnChanged;
            shutdown.Cancel();
            timer?.Dispose();
        }

        private void OnChanged(object sender, ItemChangeEventArgs e)
        {
            if (!(e.Item is Episode episode) || episode.IsVirtualItem || episode.SeriesId <= 0) return;
            var seriesId = episode.SeriesId.ToString();
            // New series are included once a full scan has completed; before that the plugin is still being set up.
            var results = Plugin.Instance?.Results;
            if (results == null || (results.Find(seriesId) == null && results.LastFullScan == null)) return;
            lock (pending) pending.Add(seriesId);
            timer.Change(Debounce, Timeout.InfiniteTimeSpan);
        }

        private async Task Flush()
        {
            var plugin = Plugin.Instance;
            if (plugin == null) return;
            List<string> ids;
            lock (pending)
            {
                ids = pending.ToList();
                pending.Clear();
            }
            if (ids.Count == 0) return;
            try
            {
                var job = plugin.Scans.TryStartSeries(ids, shutdown.Token);
                if (job == null)
                    lock (pending) pending.UnionWith(ids);
                else
                    await job.ConfigureAwait(false);
            }
            catch (Exception error)
            {
                plugin.Logger.Warn("Automatic series refresh failed: " + error.GetType().Name);
                plugin.Diagnostics.Add("WARN", "Automatic series refresh failed: " + error.GetType().Name);
            }
            lock (pending)
                if (pending.Count > 0 && !shutdown.IsCancellationRequested) timer.Change(Debounce, Timeout.InfiniteTimeSpan);
        }
    }
}
