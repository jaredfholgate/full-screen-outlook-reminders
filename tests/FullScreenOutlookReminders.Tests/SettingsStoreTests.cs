using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoad_PersistsLeadTimeAndStartupChoice()
    {
        var directory = Path.Combine(Path.GetTempPath(), "outlook-reminder-tests", Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));
        var expected = new AppSettings
        {
            LeadMinutes = 7,
            StartWithWindows = false,
            AutomaticUpdateChecks = true,
            ShowOnAllScreens = false,
            IgnoreEventsWithoutMeetingLink = true,
        };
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

    [Fact]
    public async Task Load_MigratesMissingOptInSettingsWithSafeDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), "outlook-reminder-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(path, """{"LeadMinutes":5,"StartWithWindows":true}""");

            var actual = await new SettingsStore(path).LoadAsync();

            Assert.False(actual.AutomaticUpdateChecks);
            Assert.True(actual.ShowOnAllScreens);
            Assert.False(actual.IgnoreEventsWithoutMeetingLink);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LeadTimeChanged_IgnoresUnrelatedSettingChanges()
    {
        var current = new AppSettings { LeadMinutes = 5 };

        Assert.False(AppSettings.LeadTimeChanged(
            current,
            current with { AutomaticUpdateChecks = true, ShowOnAllScreens = false }));
        Assert.True(AppSettings.LeadTimeChanged(
            current,
            current with { LeadMinutes = 6 }));
    }
}
