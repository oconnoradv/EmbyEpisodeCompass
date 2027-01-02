using EpisodeCompass.Core;
using EpisodeCompass.Server;
using MediaBrowser.Model.Logging;
using Xunit;

namespace EpisodeCompass.Tests;

/// <summary>Which scan outcomes are reported through Emby notifications, and how often.</summary>
public class ScanNotificationsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
    private readonly SettingsStore settings;
    private readonly List<ScanNotice> sent = new();
    private readonly List<string> warnings = new();

    public ScanNotificationsTests()
    {
        settings = new SettingsStore(Path.Combine(folder, "settings.json"), Path.Combine(folder, "secret.key"));
    }

    public void Dispose() => Directory.Delete(folder, true);

    private ScanNotifications Create(Action<ScanNotice> send = null) =>
        new(settings, new NotificationLog(Path.Combine(folder, "notifications.json")), () => DateTimeOffset.UtcNow,
            send ?? sent.Add, warnings.Add);

    private static ScanOutcome Outcome(JobState state, bool full = true, int unknown = 0, int failed = 0, string run = "run1") => new()
    {
        RunId = run, State = state, FullScan = full, Trigger = full ? ScanTrigger.Scheduled : ScanTrigger.LibraryChange,
        Total = 10, Done = state == JobState.Completed ? 10 : 4, Unknown = unknown, Failed = failed, Missing = 3,
        Message = "Sonarr at http://private.example refused the key"
    };

    [Theory]
    [InlineData(JobState.Completed, 0, 0, ScanEvents.Completed, LogSeverity.Info)]
    [InlineData(JobState.Completed, 2, 0, ScanEvents.Attention, LogSeverity.Warn)]
    [InlineData(JobState.Completed, 0, 1, ScanEvents.Attention, LogSeverity.Warn)]
    [InlineData(JobState.Failed, 0, 0, ScanEvents.Failed, LogSeverity.Error)]
    [InlineData(JobState.Cancelled, 0, 0, ScanEvents.Cancelled, LogSeverity.Warn)]
    public void OutcomesMapToTheirEventsWithoutDetails(JobState state, int unknown, int failed, string eventId, LogSeverity severity)
    {
        var notice = Create().OnFinished(Outcome(state, unknown: unknown, failed: failed));

        Assert.Equal((eventId, severity), (notice.EventId, notice.Severity));
        Assert.StartsWith("Scheduled full scan", notice.Description);
        Assert.DoesNotContain("private.example", notice.Title + notice.Description);
        Assert.Single(sent);
    }

    [Fact]
    public void EachOutcomeOfARunIsReportedOnceAcrossRestarts()
    {
        Assert.NotNull(Create().OnFinished(Outcome(JobState.Completed)));
        Assert.Null(Create().OnFinished(Outcome(JobState.Completed)));
        Assert.NotNull(Create().OnFinished(Outcome(JobState.Completed, run: "run2")));
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void SettingsChooseFullAndSingleSeriesScans()
    {
        Assert.Null(Create().OnFinished(Outcome(JobState.Completed, full: false, run: "a")));
        Assert.NotNull(Create().OnFinished(Outcome(JobState.Completed, run: "b")));

        settings.Write(new Settings { NotifyFullScans = false, NotifySeriesScans = true });
        Assert.Null(Create().OnFinished(Outcome(JobState.Completed, run: "c")));
        Assert.NotNull(Create().OnFinished(Outcome(JobState.Failed, full: false, run: "d")));
    }

    [Fact]
    public void ScanWithNothingToCheckIsNotReported()
    {
        var outcome = Outcome(JobState.Completed);
        outcome.Total = outcome.Done = 0;
        Assert.Null(Create().OnFinished(outcome));
        Assert.Empty(sent);
    }

    [Fact]
    public void DeliveryFailureIsLoggedAndNeverRetried()
    {
        var notifications = Create(_ => throw new InvalidOperationException("no service"));

        Assert.Null(notifications.OnFinished(Outcome(JobState.Completed)));
        Assert.Single(warnings);
        Assert.Null(Create().OnFinished(Outcome(JobState.Completed)));
        Assert.Empty(sent);
    }

    [Fact]
    public void InterruptedFullScanIsReportedOnceAndNotAfterACancel()
    {
        var interrupted = new UnfinishedScan { RunId = "run1", Started = DateTimeOffset.UtcNow.AddMinutes(-5) };
        Assert.Equal(ScanEvents.Interrupted, Create().OnStartup(interrupted).EventId);
        Assert.Null(Create().OnStartup(interrupted));

        Create().OnFinished(Outcome(JobState.Cancelled, run: "run2"));
        Assert.Null(Create().OnStartup(new UnfinishedScan { RunId = "run2", Started = DateTimeOffset.UtcNow }));
        Assert.Equal(2, sent.Count);
    }
}
