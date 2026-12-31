using System;
using System.IO;
using EpisodeCompass.Server;
using Xunit;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "ec-settings-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(folder, "settings.json");
    private string KeyFile => Path.Combine(folder, "data", "secret.key");

    private SettingsStore Store() => new SettingsStore(File_, KeyFile);

    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    [Fact]
    public void ApiKeyIsEncryptedOnDiskAndReadBack()
    {
        Store().Write(new Settings { SonarrUrl = "http://sonarr.test", SonarrApiKey = "example-key" });

        Assert.DoesNotContain("example-key", File.ReadAllText(File_));
        Assert.Equal("example-key", Store().Read().SonarrApiKey);
    }

    [Fact]
    public void PlainTextKeyFromAnEarlierBuildIsEncryptedOnRead()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(File_, "{\"SonarrUrl\":\"http://sonarr.test\",\"SonarrApiKey\":\"example-key\"}");

        Assert.Equal("example-key", Store().Read().SonarrApiKey);
        Assert.DoesNotContain("example-key", File.ReadAllText(File_));
        Assert.Equal("example-key", Store().Read().SonarrApiKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingOrDifferentKeyFileLeavesOtherSettings(bool replace)
    {
        Store().Write(new Settings { SonarrUrl = "http://sonarr.test", SonarrApiKey = "example-key" });
        if (replace) File.WriteAllBytes(KeyFile, new byte[64]);
        else File.Delete(KeyFile);

        var settings = Store().Read();

        Assert.Equal("", settings.SonarrApiKey);
        Assert.Equal("http://sonarr.test", settings.SonarrUrl);
    }
}
