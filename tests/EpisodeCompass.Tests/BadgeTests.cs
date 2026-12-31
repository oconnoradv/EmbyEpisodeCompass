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
        Assert.Equal("ec2|m=2|u=0|s=0", BadgeSpec.For(Result(), 1, new Settings(), Now).CacheKey);
        Assert.Null(BadgeSpec.For(Result(), 2, new Settings(), Now));
        Assert.Null(BadgeSpec.For(Result(), null, new Settings { ShowMissingBadges = false }, Now));
        Assert.True(BadgeSpec.For(Result(), null, new Settings(), Now.AddDays(8)).Stale);
        Assert.Null(BadgeSpec.For(new SeriesResult { State = CompletionState.Unknown }, null, new Settings(), Now));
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
            var changed = 0;
            for (var y = 0; y < 150; y++)
                for (var x = 0; x < 400; x++)
                    if (rendered.GetPixel(x, y).Red > rendered.GetPixel(x, y).Blue + 100) changed++;
            Assert.True(changed > 500, "expected a red missing badge near the top of the poster");
        }
        finally { Directory.Delete(folder, true); }
    }
}
