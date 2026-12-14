using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoad_PersistsLeadTimeAndStartupChoice()
    {
        var directory = Path.Combine(Path.GetTempPath(), "outlook-reminder-tests", Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));
        var expected = new AppSettings { LeadMinutes = 7, StartWithWindows = false };
        try
        {
            await store.SaveAsync(expected);

            var actual = await store.LoadAsync();

            Assert.Equal(expected, actual);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Normalize_ClampsLeadTimeToSupportedBounds()
    {
        Assert.Equal(0, AppSettings.Normalize(new AppSettings { LeadMinutes = -1 }).LeadMinutes);
        Assert.Equal(60, AppSettings.Normalize(new AppSettings { LeadMinutes = 99 }).LeadMinutes);
    }
}
