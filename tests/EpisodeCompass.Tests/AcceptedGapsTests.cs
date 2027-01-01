using EpisodeCompass.Core;
using EpisodeCompass.Providers;
using EpisodeCompass.Server;
using Xunit;

namespace EpisodeCompass.Tests;

public class AcceptedGapsTests
{
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static ExpectedEpisode Ep(int season, int number, int? id = null) => new()
    {
        SourceId = id, Season = season, Number = number, AirTime = Now.AddDays(-30), Title = "Title " + season + "x" + number
    };

    private static LocalEpisode Local(int season, int number) => new() { Season = season, Number = number };

    private static SeriesResult Compare(string source, ExpectedEpisode[] expected, LocalEpisode[] local, params string[] accepted)
    {
        var result = new SeriesResult();
        EpisodeComparer.Compare(result, new ExpectedSeries { Source = source, Status = AiringStatus.Ended, Episodes = expected.ToList() },
            local, false, Now, new HashSet<string>(accepted), null);
        return result;
    }

    [Fact]
    public void AFullyAcceptedSeasonWithNoFilesIsSkipped()
    {
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(2, 1, 21), Ep(2, 2, 22) }, new[] { Local(1, 1) },
            "tvmaze:21", "tvmaze:22");
        Assert.Equal(CompletionState.Complete, result.Seasons.Single(s => s.Number == 1).State);
        Assert.Equal(CompletionState.Skipped, result.Seasons.Single(s => s.Number == 2).State);
        Assert.Equal(CompletionState.Complete, result.State);

        var none = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12) }, Array.Empty<LocalEpisode>(), "tvmaze:11", "tvmaze:12");
        Assert.Equal(CompletionState.Skipped, none.State);
        Assert.Equal(0, none.Missing);
    }

    [Fact]
    public void WithoutAFullSeasonTheSeriesIsNotComplete()
    {
        // Season 1 has one file and an accepted gap; season 2 is skipped. No season is in the library in full.
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12), Ep(2, 1, 21) }, new[] { Local(1, 1) },
            "tvmaze:12", "tvmaze:21");
        Assert.Equal(CompletionState.Complete, result.Seasons.Single(s => s.Number == 1).State);
        Assert.Equal(CompletionState.Skipped, result.Seasons.Single(s => s.Number == 2).State);
        Assert.Equal(CompletionState.UpToDate, result.State);
        Assert.Equal(0, result.Missing);
    }

    [Fact]
    public void AcceptedGapsLeaveNothingMissing()
    {
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12) }, new[] { Local(1, 1) }, "tvmaze:12");
        Assert.Equal(CompletionState.UpToDate, result.State);
        Assert.Equal(CompletionState.Complete, result.Seasons.Single().State);
        Assert.Equal(0, result.Missing);
        Assert.Equal(1, result.Seasons.Single().Accepted);
        Assert.Equal("tvmaze:12", Assert.Single(result.AcceptedGaps).Key);
        Assert.Empty(result.Gaps);
    }

    [Fact]
    public void OtherGapsAreStillReported()
    {
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12), Ep(1, 3, 13) }, new[] { Local(1, 1) }, "tvmaze:12");
        Assert.Equal(CompletionState.Missing, result.State);
        Assert.Equal(1, result.Missing);
        Assert.Equal("tvmaze:13", Assert.Single(result.Gaps).Key);
    }

    [Fact]
    public void AnAcceptedEpisodeNowInEmbyIsReportedForRemoval()
    {
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12) }, new[] { Local(1, 1), Local(1, 2) }, "tvmaze:12");
        Assert.Equal(new[] { "tvmaze:12" }, result.AcceptedNowAvailable);
        Assert.Empty(result.AcceptedGaps);
        Assert.Equal(CompletionState.Complete, result.State);
    }

    [Fact]
    public void WithoutAnEpisodeIdTheKeyIncludesTheSourceAndList()
    {
        // Accepted under another list, so it does not apply to the aired order.
        var result = Compare("Sonarr", new[] { Ep(1, 1), Ep(1, 2) }, new[] { Local(1, 1) }, "sonarr:77:s1e2");
        Assert.Equal(1, result.Missing);
        Assert.Equal("sonarr:aired:s1e2", Assert.Single(result.Gaps).Key);
    }

    [Fact]
    public void UnverifiedEpisodesAreNotOfferedForAcceptance()
    {
        var result = Compare("TVmaze", new[] { Ep(1, 1, 11), Ep(1, 2, 12) }, new[] { Local(1, 1), Local(1, 9) });
        Assert.Equal(0, result.Missing);
        Assert.Empty(result.Gaps);
    }

    [Fact]
    public void StoreSurvivesReimportAndRestartAndUndoes()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ec-gaps-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "accepted-gaps.json");
            var original = new LocalSeries { ItemId = "1", ItemIds = new List<string> { "1" }, Ids = new ExternalIds("81189", null) };
            new AcceptedGaps(path).Accept(original, new[]
            {
                new EpisodeRef { Key = "tvmaze:12", Season = 1, Number = 2 },
                new EpisodeRef { Key = "tvmaze:13", Season = 1, Number = 3 }
            });
            var reimported = new LocalSeries { ItemId = "99", ItemIds = new List<string> { "99" }, Ids = new ExternalIds("81189", null) };
            var store = new AcceptedGaps(path);
            Assert.Equal(new[] { "tvmaze:12", "tvmaze:13" }, store.For(reimported).Select(e => e.Key));
            store.Remove(reimported, new[] { "tvmaze:12" });
            Assert.Equal(new[] { "tvmaze:13" }, new AcceptedGaps(path).For(original).Select(e => e.Key));
            store.Remove(original, null);
            Assert.Empty(new AcceptedGaps(path).For(reimported));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}