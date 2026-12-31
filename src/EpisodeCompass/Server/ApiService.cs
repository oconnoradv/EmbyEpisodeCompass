using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EpisodeCompass.Core;
using EpisodeCompass.Providers;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Services;
using MediaBrowser.Model.Tasks;

namespace EpisodeCompass.Server
{
    [Route("/EpisodeCompass/Settings", "GET")]
    public class GetSettings : IReturn<SettingsDto> { }

    [Route("/EpisodeCompass/Settings", "POST")]
    public class UpdateSettings : IReturn<SettingsDto>
    {
        public string SonarrUrl { get; set; }
        /// <summary>Blank keeps the saved key.</summary>
        public string SonarrApiKey { get; set; }
        public bool ClearSonarrApiKey { get; set; }
        public bool IncludeSpecials { get; set; }
        public bool ShowMissingBadges { get; set; }
        public bool ShowUpcomingBadges { get; set; }
    }

    [Route("/EpisodeCompass/SettingsLock", "POST")]
    public class SetSettingsLock : IReturn<LockDto>
    {
        public bool Locked { get; set; }
    }

    public class LockDto
    {
        public bool Locked { get; set; }
    }

    [Route("/EpisodeCompass/TestSonarr", "POST")]
    public class TestSonarr : IReturn<MessageDto>
    {
        public string SonarrUrl { get; set; }
        public string SonarrApiKey { get; set; }
    }

    [Route("/EpisodeCompass/Status", "GET")]
    public class GetStatus : IReturn<StatusDto> { }

    [Route("/EpisodeCompass/Scan", "POST")]
    public class StartScan : IReturn<MessageDto> { }

    [Route("/EpisodeCompass/Scan/{SeriesId}", "POST")]
    public class StartSeriesScan : IReturn<MessageDto>
    {
        public string SeriesId { get; set; }
    }

    [Route("/EpisodeCompass/Cancel", "POST")]
    public class CancelScan : IReturn<MessageDto> { }

    public class SettingsDto
    {
        public string SonarrUrl { get; set; }
        public bool HasSonarrApiKey { get; set; }
        public bool IncludeSpecials { get; set; }
        public bool ShowMissingBadges { get; set; }
        public bool ShowUpcomingBadges { get; set; }
        public string Version { get; set; }
        public int ReviewedRevision { get; set; }
        public int CurrentRevision { get; set; }
        public bool Locked { get; set; }
    }

    public class MessageDto
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public class StatusDto
    {
        public ScanStatus Scan { get; set; }
        public List<SeriesResult> Series { get; set; }
        public bool SettingsLocked { get; set; }
        public DateTimeOffset? LastFullScan { get; set; }
        /// <summary>Why no scheduled scan will run; null when the task has a trigger.</summary>
        public string ScheduleProblem { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    public class ApiService : IService
    {
        private static Plugin Plugin => Plugin.Instance ?? throw new InvalidOperationException("EpisodeCompass is not loaded.");

        private readonly ITaskManager tasks;

        public ApiService(ITaskManager tasks) { this.tasks = tasks; }

        public object Get(GetSettings request) => ToDto(Plugin.Settings.Read());

        public object Post(UpdateSettings request)
        {
            var saved = ReadSavedOrDefault();
            var url = (request.SonarrUrl ?? "").Trim();
            if (url.Length > 0) SonarrClient.ParseUrl(url);
            Plugin.SettingsLock.Save(ScanRunning, () => Plugin.Settings.Write(new Settings
            {
                SonarrUrl = url,
                SonarrApiKey = request.ClearSonarrApiKey ? "" : ResolveKey(saved, url, request.SonarrApiKey),
                IncludeSpecials = request.IncludeSpecials,
                ShowMissingBadges = request.ShowMissingBadges,
                ShowUpcomingBadges = request.ShowUpcomingBadges,
                ReviewedRevision = Settings.CurrentRevision
            }));
            return ToDto(Plugin.Settings.Read());
        }

        public object Post(SetSettingsLock request) =>
            new LockDto { Locked = Plugin.SettingsLock.Set(request.Locked, ScanRunning) };

        private static bool ScanRunning => Plugin.Scans.Status.State == JobState.Running;

        public async Task<object> Post(TestSonarr request)
        {
            try
            {
                var key = ResolveKey(ReadSavedOrDefault(), (request.SonarrUrl ?? "").Trim(), request.SonarrApiKey);
                using (var client = new SonarrClient(request.SonarrUrl, key))
                {
                    var version = await client.TestAsync(CancellationToken.None).ConfigureAwait(false);
                    return new MessageDto { Success = true, Message = "Connected to Sonarr " + version + "." };
                }
            }
            catch (ProviderException error)
            {
                return new MessageDto { Success = false, Message = error.Message };
            }
        }

        public object Get(GetStatus request)
        {
            var series = Plugin.Library.GetSeries().Select(s =>
                Plugin.Results.Find(s.ItemId) ?? new SeriesResult
                {
                    ItemId = s.ItemId,
                    Name = s.Name,
                    State = CompletionState.Unknown,
                    Message = "Not scanned yet."
                }).ToList();
            var scan = Plugin.Scans.Status;
            return new StatusDto
            {
                Scan = scan,
                Series = series,
                SettingsLocked = Plugin.SettingsLock.IsLocked(scan.State == JobState.Running),
                LastFullScan = Plugin.Results.LastFullScan,
                ScheduleProblem = ScheduleProblem()
            };
        }

        private string ScheduleProblem()
        {
            var task = tasks.ScheduledTasks.FirstOrDefault(w => w.ScheduledTask is ScanTask);
            if (task == null) return "Emby has not registered the Scan TV series availability task; restart Emby Server.";
            return task.Triggers == null || !task.Triggers.Any()
                ? "The Scan TV series availability task has no triggers. Add one under Scheduled Tasks."
                : null;
        }

        public object Post(StartScan request) => Start(null);

        public object Post(StartSeriesScan request)
        {
            if (string.IsNullOrEmpty(request.SeriesId)) return new MessageDto { Message = "No series was specified." };
            return Start(request.SeriesId);
        }

        public object Post(CancelScan request)
        {
            Plugin.Scans.Cancel();
            return new MessageDto { Success = true, Message = "Cancellation requested." };
        }

        private static MessageDto Start(string itemId)
        {
            // A single-series scan asks for fresh source data; full scans use the cache.
            var job = Plugin.Scans.TryStart(itemId, itemId != null, CancellationToken.None);
            if (job != null) Plugin.SettingsLock.Set(true, true);
            return job == null
                ? new MessageDto { Message = "A scan is already running." }
                : new MessageDto { Success = true, Message = "Scan started." };
        }

        private static Settings ReadSavedOrDefault()
        {
            try { return Plugin.Settings.Read(); }
            catch (System.IO.InvalidDataException) { return new Settings(); }
        }

        // The saved key is only reused for the saved URL, so it cannot be redirected to another server.
        private static string ResolveKey(Settings saved, string url, string entered)
        {
            if (!string.IsNullOrWhiteSpace(entered)) return entered.Trim();
            return string.Equals(url.TrimEnd('/'), (saved.SonarrUrl ?? "").TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
                ? saved.SonarrApiKey : "";
        }

        private static SettingsDto ToDto(Settings s) => new SettingsDto
        {
            SonarrUrl = s.SonarrUrl,
            HasSonarrApiKey = !string.IsNullOrEmpty(s.SonarrApiKey),
            IncludeSpecials = s.IncludeSpecials,
            ShowMissingBadges = s.ShowMissingBadges,
            ShowUpcomingBadges = s.ShowUpcomingBadges,
            Version = typeof(ApiService).Assembly.GetName().Version.ToString(3),
            ReviewedRevision = s.ReviewedRevision,
            CurrentRevision = Settings.CurrentRevision,
            Locked = Plugin.SettingsLock.IsLocked(ScanRunning)
        };
    }
}
