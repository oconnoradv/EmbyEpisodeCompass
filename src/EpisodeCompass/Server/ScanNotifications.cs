using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Emby.Notifications;
using MediaBrowser.Controller.Notifications;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Logging;

namespace EpisodeCompass.Server
{
    /// <summary>Notification event IDs; administrators choose which of them Emby sends, and to whom.</summary>
    public static class ScanEvents
    {
        public const string Completed = "episodecompass.scan.completed";
        public const string Attention = "episodecompass.scan.attention";
        public const string Failed = "episodecompass.scan.failed";
        public const string Cancelled = "episodecompass.scan.cancelled";
        public const string Interrupted = "episodecompass.scan.interrupted";

        public static readonly IReadOnlyList<string> All = new[] { Completed, Attention, Failed, Cancelled, Interrupted };
    }

    /// <summary>One notification for Emby to deliver. It never names series, servers or keys.</summary>
    public sealed class ScanNotice
    {
        public string EventId { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public DateTimeOffset Date { get; set; }
        public LogSeverity Severity { get; set; }
    }

    /// <summary>
    /// The scan outcomes already decided, by run ID, so a run is reported at most once per outcome across status polls,
    /// restarts and resumed scans. A decision is recorded before sending and never retried.
    /// </summary>
    public sealed class NotificationLog
    {
        private const int Keep = 200;

        private sealed class Document
        {
            public List<string> Sent { get; set; } = new List<string>();
        }

        private readonly string path;
        private readonly object sync = new object();
        private List<string> sent;

        public NotificationLog(string path) { this.path = path; }

        /// <summary>Records the outcome of a run; false when it was already recorded.</summary>
        public bool TryRecord(string runId, string eventId)
        {
            lock (sync)
            {
                var all = Load();
                var key = runId + " " + eventId;
                if (all.Contains(key)) return false;
                all.Add(key);
                if (all.Count > Keep) all.RemoveRange(0, all.Count - Keep);
                JsonFile.Write(path, new Document { Sent = all });
                return true;
            }
        }

        /// <summary>An outcome was recorded for this run.</summary>
        public bool HasRun(string runId)
        {
            lock (sync) return Load().Any(k => k.StartsWith(runId + " ", StringComparison.Ordinal));
        }

        private List<string> Load() => sent ?? (sent = JsonFile.Read<Document>(path)?.Sent ?? new List<string>());
    }

    /// <summary>Decides which scan outcomes to report and words them. Delivery problems never affect a scan.</summary>
    public sealed class ScanNotifications
    {
        private readonly SettingsStore settings;
        private readonly NotificationLog log;
        private readonly Func<DateTimeOffset> clock;
        private readonly Action<ScanNotice> send;
        private readonly Action<string> warn;

        public ScanNotifications(SettingsStore settings, NotificationLog log, Func<DateTimeOffset> clock,
            Action<ScanNotice> send, Action<string> warn)
        {
            this.settings = settings;
            this.log = log;
            this.clock = clock;
            this.send = send;
            this.warn = warn;
        }

        /// <summary>Reports a finished scan; returns the notice that was sent, or null.</summary>
        public ScanNotice OnFinished(ScanOutcome outcome)
        {
            if (outcome?.RunId == null || outcome.State == JobState.Running || outcome.State == JobState.Idle) return null;
            // A scan that had nothing to check, such as a change to an ignored series, is not news.
            if (outcome.State == JobState.Completed && outcome.Total == 0) return null;
            var notice = Describe(outcome, clock());
            if (!log.TryRecord(outcome.RunId, notice.EventId)) return null;
            var options = Read();
            return (outcome.FullScan ? options.NotifyFullScans : options.NotifySeriesScans) ? Send(notice) : null;
        }

        /// <summary>Reports a full scan that a restart interrupted before it recorded any outcome.</summary>
        public ScanNotice OnStartup(UnfinishedScan unfinished)
        {
            if (unfinished?.RunId == null || log.HasRun(unfinished.RunId)) return null;
            if (!log.TryRecord(unfinished.RunId, ScanEvents.Interrupted)) return null;
            if (!Read().NotifyFullScans) return null;
            return Send(new ScanNotice
            {
                EventId = ScanEvents.Interrupted,
                Title = "Episode Compass: scan interrupted",
                Description = "A full scan started " + Format(unfinished.Started) +
                    " did not finish, probably because Emby Server restarted. The next full scan within 6 hours continues where it stopped.",
                Date = clock(),
                Severity = LogSeverity.Warn
            });
        }

        private Settings Read()
        {
            try { return settings.Read(); }
            catch (System.IO.InvalidDataException) { return new Settings(); }
        }

        private ScanNotice Send(ScanNotice notice)
        {
            try
            {
                send(notice);
                return notice;
            }
            catch (Exception error)
            {
                warn("Scan notification could not be sent: " + error.GetType().Name);
                return null;
            }
        }

        internal static ScanNotice Describe(ScanOutcome o, DateTimeOffset now)
        {
            var scope = Scope(o.Trigger);
            var progress = o.Done + " of " + o.Total + " series";
            var notice = new ScanNotice { Date = now };
            switch (o.State)
            {
                case JobState.Failed:
                    notice.EventId = ScanEvents.Failed;
                    notice.Title = "Episode Compass: scan failed";
                    notice.Description = scope + " failed after " + progress + ". The plugin page shows the reason; results from before the failure were kept.";
                    notice.Severity = LogSeverity.Error;
                    break;
                case JobState.Cancelled:
                    notice.EventId = ScanEvents.Cancelled;
                    notice.Title = "Episode Compass: scan cancelled";
                    notice.Description = scope + " was cancelled after " + progress + ". Completed results were kept." +
                        (o.FullScan ? " The next full scan within 6 hours continues where it stopped." : "");
                    notice.Severity = LogSeverity.Warn;
                    break;
                default:
                    var problems = new List<string>();
                    if (o.Failed > 0) problems.Add(o.Failed + " could not be refreshed");
                    if (o.Unknown > 0) problems.Add(o.Unknown + " could not be matched or checked");
                    var missing = o.Missing == 0 ? "none are missing aired episodes" : o.Missing + " with missing aired episodes";
                    if (problems.Count > 0)
                    {
                        notice.EventId = ScanEvents.Attention;
                        notice.Title = "Episode Compass: scan needs attention";
                        notice.Description = scope + " checked " + progress + ": " + string.Join(" and ", problems) +
                            ", so their results are unknown or out of date. See the plugin page.";
                        notice.Severity = LogSeverity.Warn;
                    }
                    else
                    {
                        notice.EventId = ScanEvents.Completed;
                        notice.Title = "Episode Compass: scan completed";
                        notice.Description = scope + " checked " + progress + "; " + missing + ".";
                        notice.Severity = LogSeverity.Info;
                    }
                    break;
            }
            return notice;
        }

        private static string Scope(ScanTrigger trigger)
        {
            switch (trigger)
            {
                case ScanTrigger.Scheduled: return "Scheduled full scan";
                case ScanTrigger.Series: return "Series scan";
                case ScanTrigger.LibraryChange: return "Automatic refresh after file changes";
                default: return "Full scan";
            }
        }

        private static string Format(DateTimeOffset value) =>
            value.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
    }

    /// <summary>Lists the scan events in Emby's notification settings, where administrators pick events and recipients.</summary>
    public class ScanNotificationTypes : INotificationTypeFactory
    {
        private const string CategoryId = "episodecompass";

        private static readonly Dictionary<string, string[]> Names = new Dictionary<string, string[]>
        {
            ["en"] = new[] { "Episode Compass", "Scan completed", "Scan needs attention", "Scan failed", "Scan cancelled", "Scan interrupted" },
            ["de"] = new[] { "Episode Compass", "Scan abgeschlossen", "Scan erfordert Aufmerksamkeit", "Scan fehlgeschlagen", "Scan abgebrochen", "Scan unterbrochen" },
            ["ja"] = new[] { "Episode Compass", "スキャン完了", "スキャンに要確認あり", "スキャン失敗", "スキャン中止", "スキャン中断" }
        };

        public List<NotificationTypeInfo> GetNotificationTypes(string language)
        {
            var code = (language ?? "en").Split('-', '_')[0].ToLowerInvariant();
            var names = Names.TryGetValue(code, out var found) ? found : Names["en"];
            return ScanEvents.All.Select((id, index) => new NotificationTypeInfo
            {
                Id = id, Name = names[index + 1], CategoryId = CategoryId, CategoryName = names[0]
            }).ToList();
        }
    }

    /// <summary>Sends scan outcomes through Emby's notification manager, to the services administrators set up in Emby.</summary>
    public class ScanNotifier : IServerEntryPoint
    {
        private readonly INotificationManager manager;
        private ScanNotifications notifications;
        private ScanService scans;

        public ScanNotifier(INotificationManager manager) { this.manager = manager; }

        public void Run()
        {
            var plugin = Plugin.Instance;
            if (plugin == null) return;
            void Warn(string message)
            {
                plugin.Logger.Warn(message);
                plugin.Diagnostics.Add("WARN", message);
            }
            notifications = new ScanNotifications(plugin.Settings, plugin.Notifications, () => DateTimeOffset.UtcNow,
                notice => Task.Run(() =>
                {
                    try
                    {
                        manager.SendNotification(new NotificationRequest
                        {
                            EventId = notice.EventId, Title = notice.Title, Description = notice.Description,
                            Date = notice.Date, Severity = notice.Severity, Plugin = plugin
                        });
                    }
                    catch (Exception error) { Warn("Scan notification could not be sent: " + error.GetType().Name); }
                }), Warn);
            scans = plugin.Scans;
            scans.Finished += OnFinished;
            try
            {
                if (scans.Status.State != JobState.Running) notifications.OnStartup(plugin.Results.Unfinished);
            }
            catch (Exception error) { Warn("Scan notification check failed: " + error.GetType().Name); }
        }

        private void OnFinished(ScanOutcome outcome) => notifications?.OnFinished(outcome);

        public void Dispose()
        {
            if (scans != null) scans.Finished -= OnFinished;
        }
    }
}
