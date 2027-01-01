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
        Assert.Equal("ec5|m=2|u=0|s=0|l=en", BadgeSpec.For(Result(), 1, new Settings(), Now).CacheKey);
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

        Assert.Equal("ec5|m=2|u=10|s=0|l=en", BadgeSpec.For(result, null, current, Now).CacheKey);
        Assert.Equal("ec5|m=8|u=10|s=0|l=en", BadgeSpec.For(result, null, new Settings(), Now).CacheKey);
        Assert.Equal("ec5|m=5|u=0|s=0|l=en", BadgeSpec.For(result, 1, current, Now).CacheKey);
    }

    [Fact]
    public void StatusBadgeFollowsItsSettingAndSurvivesHiddenCounts()
    {
        var result = Result();
        result.Airing = AiringStatus.Continuing;
        Assert.Equal("ec5|m=2|u=0|s=0|a=CONTINUING|l=en", BadgeSpec.For(result, null, new Settings(), Now).CacheKey);
        Assert.Equal("ec5|m=2|u=0|s=0|l=en", BadgeSpec.For(result, 1, new Settings(), Now).CacheKey);
        Assert.Equal("ec5|m=0|u=0|s=0|a=CONTINUING|l=en", BadgeSpec.For(result, null, new Settings(), Now, true).CacheKey);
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

    private static WordBitmap Drawn(string text, int width = 40, byte ink = 255) => new()
    {
        Text = text, Width = width, Pixels = Convert.ToBase64String(Enumerable.Repeat(ink, width * WordBitmap.Height).ToArray())
    };

    private static Dictionary<string, WordBitmap> AllDrawn(byte ink = 255) =>
        BadgeLanguages.Kinds.ToDictionary(k => k, k => Drawn(k, 40, ink));

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void BuiltInLetteringCoversEnglishAndGermanWords(string code)
    {
        foreach (var word in BadgeLanguages.Find(code).Words.Values)
            Assert.True(BadgeRenderer.CanStroke(word), code + " " + word);
    }

    [Fact]
    public void OtherLanguagesStayEnglishUntilAllFourWordsAreDrawn()
    {
        Assert.Equal("en", new BadgeWordSet("fr").Language);
        var three = AllDrawn();
        three.Remove(BadgeLanguages.Ended);
        Assert.Equal("l=en", new BadgeWordSet("fr", "fr", three).CacheKey);
        // Words drawn for another language are not used.
        Assert.Equal("en", new BadgeWordSet("fr", "it", AllDrawn()).Language);

        var french = new BadgeWordSet("fr", "fr", AllDrawn());
        Assert.Equal("fr", french.Language);
        Assert.StartsWith("l=fr|", french.CacheKey);
        Assert.NotEqual(french.CacheKey, new BadgeWordSet("fr", "fr", AllDrawn(200)).CacheKey);
        Assert.Equal("l=de", new BadgeWordSet("de").CacheKey);
        Assert.Equal("FEHLEND", new BadgeWordSet("de")[BadgeLanguages.Missing].Stroked);
    }

    [Theory]
    [InlineData("", 40, 40 * 64)]
    [InlineData("word", 0, 0)]
    [InlineData("word", 641, 641 * 64)]
    [InlineData("word", 40, 40 * 64 - 1)]
    [InlineData("word", 40, -1)]
    public void UnusableDrawnWordsAreRefused(string text, int width, int bytes)
    {
        var word = new WordBitmap
        {
            Text = text, Width = width,
            Pixels = bytes < 0 ? "not base64!" : Convert.ToBase64String(Enumerable.Repeat((byte)255, bytes).ToArray())
        };
        Assert.Null(word.Decode(out var problem));
        Assert.NotNull(problem);
        Assert.Null(Drawn("blank", 10, 0).Decode(out _));
        Assert.NotNull(Drawn("ok").Decode(out _));
    }

    [Fact]
    public void OverridesAreSavedValidatedAndClearable()
    {
        var folder = Directory.CreateTempSubdirectory("episodecompass").FullName;
        try
        {
            var file = Path.Combine(folder, "badge-words.json");
            var store = new BadgeWordStore(file);
            Assert.Throws<ArgumentException>(() => store.SetOverride(BadgeLanguages.Missing, Drawn("x", 0)));
            Assert.False(File.Exists(file));

            var before = store.For("en").CacheKey;
            store.SetOverride(BadgeLanguages.Missing, Drawn("GONE"));
            var reloaded = new BadgeWordStore(file);
            Assert.Equal("GONE", reloaded.OverrideTexts()[BadgeLanguages.Missing]);
            Assert.NotNull(reloaded.For("en")[BadgeLanguages.Missing].Coverage);
            Assert.NotEqual(before, reloaded.For("en").CacheKey);

            reloaded.SetOverride(BadgeLanguages.Missing, null);
            Assert.Equal(before, new BadgeWordStore(file).For("en").CacheKey);
            Assert.Throws<ArgumentException>(() => store.SetRendered("fr", new Dictionary<string, WordBitmap>()));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData("he", true)]
    [InlineData("fr", false)]
    public void RightToLeftWordsPutTheCountAndMarkerOnTheRight(string code, bool rightToLeft)
    {
        var words = AllDrawn();
        foreach (var word in words.Values) word.RightToLeft = rightToLeft;
        using var preview = SKBitmap.Decode(BadgeRenderer.Preview(new BadgeWordSet(code, code, words)));
        int Red(int from, int to)
        {
            var count = 0;
            for (var y = 300; y < preview.Height; y++)
                for (var x = from; x < to; x++)
                    if (preview.GetPixel(x, y).Red > preview.GetPixel(x, y).Blue + 100) count++;
            return count;
        }
        Assert.Equal(rightToLeft, Red(preview.Width - 40, preview.Width) > Red(0, 40));
    }
}