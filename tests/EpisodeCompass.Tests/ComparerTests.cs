using EpisodeCompass.Core;
using Xunit;

namespace EpisodeCompass.Tests;

public class ComparerTests
{
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static ExpectedEpisode Ep(int season, int? number, int? days = -30, string title = null) => new()
    {
        Season = season,
        Number = number,
        AirTime = days.HasValue ? Now.AddDays(days.Value) : null,
        Title = title ?? "Title " + season + "x" + number,
        IsSpecial = season == 0
    };

    private static LocalEpisode Local(int? season, int? number, int? end = null, string title = null) =>
        new() { Season = season, Number = number, NumberEnd = end, Title = title };

    private static SeriesResult Compare(AiringStatus status, ExpectedEpisode[] expected, LocalEpisode[] local, bool specials = false)
    {
        var result = new SeriesResult();
        EpisodeComparer.Compare(result, new ExpectedSeries { Status = status, Episodes = expected.ToList() }, local, specials, Now);
        return result;
    }

    [Fact]
    public void EndedSeriesWithEverythingIsComplete()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(1, 2) }, new[] { Local(1, 1), Local(1, 2) });
        Assert.Equal(CompletionState.Complete, result.State);
        Assert.Equal(CompletionState.Complete, result.Seasons.Single().State);
    }

    [Fact]
    public void OngoingSeriesReportsMissingAndUpcomingTogether()
    {
        var result = Compare(AiringStatus.Continuing,
            new[] { Ep(1, 1), Ep(1, 2), Ep(1, 3, 7), Ep(2, 1, 60) }, new[] { Local(1, 1) });
        Assert.Equal(CompletionState.Missing, result.State);
        Assert.Equal(1, result.Missing);
        Assert.Equal(2, result.Upcoming);
        var first = result.Seasons[0];
        Assert.Equal(CompletionState.Missing, first.State);
        Assert.Equal(new[] { 2 }, first.MissingEpisodes);
        Assert.Equal(CompletionState.NotAired, result.Seasons[1].State);
    }

    [Fact]
    public void OngoingSeriesWithAllAiredIsUpToDateNotComplete()
    {
        var result = Compare(AiringStatus.Continuing, new[] { Ep(1, 1), Ep(2, 1) }, new[] { Local(1, 1), Local(2, 1) });
        Assert.Equal(CompletionState.UpToDate, result.State);
        Assert.Equal(CompletionState.Complete, result.Seasons[0].State);
        Assert.Equal(CompletionState.UpToDate, result.Seasons[1].State);
    }

    [Fact]
    public void UnknownAirDatePreventsCompleteWithoutBeingMissing()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(1, 2, null) }, new[] { Local(1, 1) });
        Assert.Equal(CompletionState.Unknown, result.State);
        Assert.Equal(0, result.Missing);
        Assert.Equal(1, result.UnknownDate);
    }

    [Theory]
    [InlineData(AiringStatus.Continuing, 2, CompletionState.UpToDate)]
    [InlineData(AiringStatus.Ended, 2, CompletionState.Unknown)]
    [InlineData(AiringStatus.Continuing, 1, CompletionState.Unknown)]
    public void UndatedEpisodesOnlyPassInALaterSeasonOfAContinuingSeries(AiringStatus status, int undatedSeason, CompletionState state)
    {
        var result = Compare(status, new[] { Ep(1, 1), Ep(undatedSeason, 2, null) }, new[] { Local(1, 1) });
        Assert.Equal(state, result.State);
        Assert.Equal(1, result.UnknownDate);
    }

    [Fact]
    public void FilesWithoutAirDatesCountAsAired()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, null), Ep(1, 2, null) }, new[] { Local(1, 1), Local(1, 2) });
        Assert.Equal(CompletionState.Complete, result.State);
        Assert.Null(result.Message);
    }

    [Fact]
    public void ReasonNamesTheSeasonAndEpisodes()
    {
        var result = Compare(AiringStatus.Ended,
            new[] { Ep(1, 1), Ep(1, 2, null), Ep(1, 3, null), Ep(1, 5, null) }, new[] { Local(1, 1) });
        Assert.Equal("Season 1 E2-E3, E5 have no air date in the source and are not in Emby.", result.Message);
    }

    [Fact]
    public void DateOnlyEpisodeIsNotMissingUntilTheDayHasPassed()
    {
        var today = new ExpectedEpisode { Season = 1, Number = 1, AirDate = Now.UtcDateTime.Date };
        var yesterday = new ExpectedEpisode { Season = 1, Number = 2, AirDate = Now.UtcDateTime.Date.AddDays(-1) };
        var result = Compare(AiringStatus.Continuing, new[] { today, yesterday }, Array.Empty<LocalEpisode>());
        Assert.Equal(1, result.Missing);
        Assert.Equal(1, result.Upcoming);
    }

    [Fact]
    public void MultiEpisodeFileCoversItsWholeRange()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(1, 2), Ep(1, 3) }, new[] { Local(1, 1, 3) });
        Assert.Equal(CompletionState.Complete, result.State);
    }

    [Fact]
    public void NoLocalEpisodesMeansEverythingAiredIsMissing()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(2, 1) }, Array.Empty<LocalEpisode>());
        Assert.Equal(2, result.Missing);
    }

    [Fact]
    public void DifferentNumberingIsUnverifiedRatherThanMissing()
    {
        // Emby holds absolute numbering (S1E1-4); the source splits the same episodes into two seasons.
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(1, 2), Ep(2, 1), Ep(2, 2) },
            new[] { Local(1, 1), Local(1, 2), Local(1, 3), Local(1, 4) });
        Assert.Equal(0, result.Missing);
        Assert.Equal(2, result.Unverified);
        Assert.Equal(CompletionState.Unknown, result.State);
    }

    [Fact]
    public void UnnumberedEmbyEpisodesMakeGapsUnverified()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1), Ep(1, 2) }, new[] { Local(1, 1), Local(1, null) });
        Assert.Equal(0, result.Missing);
        Assert.Equal(1, result.Unverified);
    }

    [Fact]
    public void UnlistedEmbyEpisodesPreventCompleteStatus()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1) }, new[] { Local(1, 1), Local(1, 2) });
        Assert.Equal(CompletionState.UpToDate, result.State);
    }

    [Fact]
    public void EmptyEpisodeListIsUnknown()
    {
        var result = Compare(AiringStatus.Ended, Array.Empty<ExpectedEpisode>(), new[] { Local(1, 1) });
        Assert.Equal(CompletionState.Unknown, result.State);
    }

    [Fact]
    public void SpecialsAreIgnoredUnlessEnabled()
    {
        var expected = new[] { Ep(1, 1), Ep(0, 1) };
        var local = new[] { Local(1, 1) };
        Assert.Equal(CompletionState.Complete, Compare(AiringStatus.Ended, expected, local).State);
        Assert.Equal(1, Compare(AiringStatus.Ended, expected, local, specials: true).Missing);
    }

    [Fact]
    public void UnnumberedSpecialMatchesOnlyByTitleAndIsNeverAssumedMissing()
    {
        var expected = new[] { Ep(1, 1), Ep(0, null, -10, "The Christmas Special"), Ep(0, null, -5, "Behind the Scenes") };
        var result = Compare(AiringStatus.Ended, expected,
            new[] { Local(1, 1), Local(0, 4, title: "The Christmas special!") }, specials: true);
        var specials = result.Seasons.Single(s => s.Number == 0);
        Assert.Equal(1, specials.Available);
        Assert.Equal(1, specials.Unverified);
        Assert.Equal(0, result.Missing);
        Assert.Equal(CompletionState.Unknown, result.State);
    }

    private static LocalEpisode Dated(int season, int number, int days, string title = null) =>
        new() { Season = season, Number = number, PremiereDate = Now.AddDays(days), Title = title };

    [Fact]
    public void FileNumberedDifferentlyIsMatchedByOriginalAirDate()
    {
        // Emby numbers the second episode E5; the source calls it E2.
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, -20), Ep(1, 2, -13) },
            new[] { Dated(1, 1, -20), Dated(1, 5, -13) });
        Assert.Equal(CompletionState.Complete, result.State);
        Assert.Equal(1, result.MatchedByDate);
        Assert.Contains("Season 1 E2 matched to Emby files by original air date", Assert.Single(result.Attention));
    }

    [Fact]
    public void FileWithoutDateIsMatchedByTitle()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, -20, "Arrival"), Ep(1, 2, -13, "The Long Night") },
            new[] { Local(1, 1), Local(1, 9, title: "The long night") });
        Assert.Equal(CompletionState.Complete, result.State);
        Assert.Equal(1, result.MatchedByTitle);
    }

    [Fact]
    public void SameDayEpisodesAreToldApartByTitle()
    {
        // E1 and E2 aired the same day and only E2 is in Emby, under another number.
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, -7, "First Half"), Ep(1, 2, -7, "Second Half") },
            new[] { Dated(1, 7, -7, "Second Half") });
        Assert.Equal(new[] { 1 }, result.Seasons.Single().MissingEpisodes);
        Assert.Equal(1, result.MatchedByDate);
    }

    [Fact]
    public void SameDayEpisodesThatCannotBeToldApartAreUnverifiedNotMissingOrComplete()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, -7, "First Half"), Ep(1, 2, -7, "Second Half") },
            new[] { Dated(1, 7, -7) });
        Assert.Equal(0, result.Missing);
        Assert.Equal(2, result.Unverified);
        Assert.Equal(CompletionState.Unknown, result.State);
        Assert.Contains("Season 1 E1-E2 not confirmed missing", result.Message);
    }

    [Fact]
    public void TwoFilesClaimingOneEpisodeAreNotMatched()
    {
        var result = Compare(AiringStatus.Ended, new[] { Ep(1, 1, -7, "Pilot Episode") },
            new[] { Dated(1, 8, -7), Dated(1, 9, -7) });
        Assert.Equal(0, result.Missing);
        Assert.Equal(1, result.Unverified);
        Assert.Equal(0, result.MatchedByDate);
    }

    [Fact]
    public void DifferingEpisodeOrderLeavesGapsUnverified()
    {
        var expected = new ExpectedSeries
        {
            Status = AiringStatus.Ended, Episodes = new() { Ep(1, 1), Ep(1, 2) },
            NumberingNote = "Emby shows this series in DVD order."
        };
        var result = new SeriesResult();
        EpisodeComparer.Compare(result, expected, new[] { Local(1, 1) }, false, Now);
        Assert.Equal(0, result.Missing);
        Assert.Equal(1, result.Unverified);
        Assert.Equal("Emby shows this series in DVD order.", result.Seasons.Single().Note);
    }
}
