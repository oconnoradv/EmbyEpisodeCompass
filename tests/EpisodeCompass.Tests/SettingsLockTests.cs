using EpisodeCompass.Server;
using Xunit;

namespace EpisodeCompass.Tests;

public class SettingsLockTests
{
    [Fact]
    public void StartsLockedAndRelocksAfterSave()
    {
        var settings = new SettingsLock();
        var writes = 0;
        Assert.Throws<InvalidOperationException>(() => settings.Save(false, () => writes++));

        Assert.False(settings.Set(false, false));
        settings.Save(false, () => writes++);

        Assert.Equal(1, writes);
        Assert.True(settings.IsLocked(false));
    }

    [Fact]
    public void RunningScanLocksAndRefusesUnlock()
    {
        var settings = new SettingsLock();
        settings.Set(false, false);

        Assert.True(settings.IsLocked(true));
        Assert.True(settings.IsLocked(false));
        Assert.True(settings.Set(false, true));
        Assert.Throws<InvalidOperationException>(() => settings.Save(true, () => { }));
    }
}
