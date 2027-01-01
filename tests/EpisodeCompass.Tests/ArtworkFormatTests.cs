using EpisodeCompass.Badges;
using Xunit;

namespace EpisodeCompass.Tests;

public class ArtworkFormatTests
{
    private static byte[] Ascii(string s) => s.Select(c => (byte)c).ToArray();

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "JPEG")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "PNG")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, "unknown")]
    [InlineData(new byte[0], "unknown")]
    public void DetectsFromBytes(byte[] header, string expected) =>
        Assert.Equal(expected, ArtworkFormat.Detect(header, header.Length));

    [Theory]
    [InlineData("RIFF\0\0\0\0WEBPVP8 ", "WebP")]
    [InlineData("GIF89a", "GIF")]
    [InlineData("\0\0\0\u001cftypavif", "AVIF")]
    [InlineData("\0\0\0\u0018ftypheic", "HEIF")]
    [InlineData("BM", "BMP")]
    public void NamesFormatsThatCannotBeBadged(string header, string expected)
    {
        var bytes = Ascii(header);
        Assert.Equal(expected, ArtworkFormat.Detect(bytes, bytes.Length));
        Assert.False(ArtworkFormat.CanBadge(expected));
    }

    [Fact]
    public void UsesContentNotExtension()
    {
        var file = Path.Combine(Path.GetTempPath(), "ec-artwork-" + Guid.NewGuid().ToString("N") + ".jpg");
        try
        {
            File.WriteAllBytes(file, Ascii("RIFF\u0024\0\0\0WEBPVP8 ").Concat(new byte[64]).ToArray());
            Assert.Equal("WebP", ArtworkFormat.Detect(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void NoLocalFileIsNotReported() => Assert.Null(ArtworkFormat.Detect(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
}
