using EpisodeCompass.Badges;
using EpisodeCompass.Core;
using EpisodeCompass.Server;
using SkiaSharp;
using Xunit;

namespace EpisodeCompass.Tests;

public class BadgeTests
{
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static SeriesResult Result() => new()
    {
        State = CompletionState.Missing,
        Missing = 2,
        LastSuccess = Now,
        Seasons = new() { new SeasonResult { Number = 1, Missing = 2 }, new SeasonResult { Number = 2 } }
    };

    [Fact]
    public void BadgesFollowSeasonSettingsAndFreshness()
    {
        Assert.Equal("ec4|m=2|u=0|s=0", BadgeSpec.For(Result(), 1, new Settings(), Now).CacheKey);
        Assert.Null(BadgeSpec.For(Result(), 2, new Settings(), Now));
        Assert.Null(BadgeSpec.For(Result(), null, new Settings { ShowMissingBadges = false }, Now));
        Assert.True(BadgeSpec.For(Result(), null, new Settings(), Now.AddDays(8)).Stale);
        Assert.Null(BadgeSpec.For(new SeriesResult { State = CompletionState.Unknown }, null, new Settings(), Now));
    }

    [Fact]
    public void SeriesBadgeCanCountOnlyTheCurrentSeason()
    {
        var result = new SeriesResult
        {
            Missing = 8,
            Upcoming = 10,
            LastSuccess = Now,
            Seasons = new()
            {
                new SeasonResult { Number = 0, Aired = 1, Missing = 1 },
                new SeasonResult { Number = 1, Aired = 10, Missing = 5 },
                new SeasonResult { Number = 2, Aired = 4, Missing = 2, Upcoming = 6 },
                new SeasonResult { Number = 3, Upcoming = 4 }
            }
        };
        var current = new Settings { SeriesBadgeCurrentSeasonOnly = true };

        Assert.Equal("ec4|m=2|u=10|s=0", BadgeSpec.For(result, null, current, Now).CacheKey);
        Assert.Equal("ec4|m=8|u=10|s=0", BadgeSpec.For(result, null, new Settings(), Now).CacheKey);
        Assert.Equal("ec4|m=5|u=0|s=0", BadgeSpec.For(result, 1, current, Now).CacheKey);
    }

    [Fact]
    public void StatusBadgeFollowsItsSettingAndSurvivesHiddenCounts()
    {
        var result = Result();
        result.Airing = AiringStatus.Continuing;
        Assert.Equal("ec4|m=2|u=0|s=0|a=CONTINUING", BadgeSpec.For(result, null, new Settings(), Now).CacheKey);
        Assert.Equal("ec4|m=2|u=0|s=0", BadgeSpec.For(result, 1, new Settings(), Now).CacheKey);
        Assert.Equal("ec4|m=0|u=0|s=0|a=CONTINUING", BadgeSpec.For(result, null, new Settings(), Now, true).CacheKey);
        Assert.Null(BadgeSpec.For(result, 1, new Settings(), Now, true));

        result.Airing = AiringStatus.Ended;
        Assert.Null(BadgeSpec.For(result, null, new Settings(), Now, true));
        Assert.Equal("ENDED", BadgeSpec.For(result, null, new Settings { ShowEndedBadge = true }, Now).Airing);
    }

    [Fact]
    public void HiddenBadgesAreRememberedPerPosterAcrossRestart()
    {
        var folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
        try
        {
            var file = Path.Combine(folder, "overrides.json");
            new BadgeOverrides(file).Set(new[] { "1", "2" }, null, true);
            new BadgeOverrides(file).Set(new[] { "1" }, 3, true);
            var reloaded = new BadgeOverrides(file);
            Assert.True(reloaded.IsHidden(new[] { "2" }, null));
            Assert.True(reloaded.IsHidden(new[] { "1" }, 3));
            Assert.False(reloaded.IsHidden(new[] { "1" }, 1));

            reloaded.Set(new[] { "1", "2" }, null, false);
            Assert.False(new BadgeOverrides(file).IsHidden(new[] { "1", "2" }, null));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".png")]
    public void RendersOntoACopyAndLeavesTheOriginalUntouched(string extension)
    {
        var folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
        try
        {
            var input = Path.Combine(folder, "poster" + extension);
            var output = Path.Combine(folder, "enhanced" + extension);
            using (var bitmap = new SKBitmap(400, 600))
            {
                bitmap.Erase(SKColors.Gray);
                using var data = bitmap.Encode(extension == ".jpg" ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 90);
                File.WriteAllBytes(input, data.ToArray());
            }
            var original = File.ReadAllBytes(input);

            BadgeRenderer.Render(input, output, new BadgeSpec { Missing = 3, Upcoming = 1, Stale = true });

            Assert.Equal(original, File.ReadAllBytes(input));
            using var rendered = SKBitmap.Decode(output);
            Assert.Equal((400, 600), (rendered.Width, rendered.Height));
            var red = 0;
            for (var y = 450; y < 600; y++)
                for (var x = 0; x < 400; x++)
                    if (rendered.GetPixel(x, y).Red > rendered.GetPixel(x, y).Blue + 100) red++;
            Assert.True(red > 200, "expected a red missing marker near the bottom of the poster");
            // The top, where season titles usually sit, is left alone.
            Assert.InRange(rendered.GetPixel(20, 20).Red, 125, 131);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void WebPIsCopiedWithoutBeingDecodedWhateverItsFileName()
    {
        var folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
        try
        {
            var input = Path.Combine(folder, "poster.jpg");
            var output = Path.Combine(folder, "enhanced.jpg");
            using (var bitmap = new SKBitmap(40, 60))
            {
                bitmap.Erase(SKColors.Gray);
                using var data = bitmap.Encode(SKEncodedImageFormat.Webp, 90);
                File.WriteAllBytes(input, data.ToArray());
            }

            BadgeRenderer.Render(input, output, new BadgeSpec { Missing = 3 });

            Assert.Equal(File.ReadAllBytes(input), File.ReadAllBytes(output));
        }
        finally { Directory.Delete(folder, true); }
    }
}
