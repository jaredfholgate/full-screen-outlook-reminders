using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoad_PersistsLeadTimeAndStartupChoice()
    {
        var directory = Path.Combine(Path.GetTempPath(), "outlook-reminder-tests", Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));
        var expected = AppSettings.Normalize(new AppSettings
        {
            LeadMinutes = 7,
            StartWithWindows = false,
            AutomaticUpdateChecks = true,
            AutomaticUpgrades = true,
            ShowOnAllScreens = false,
            IgnoreEventsWithoutMeetingLink = true,
            CalendarLookAheadHours = 72,
            UpcomingMeetingCount = 15,
            TrayClickAction = TrayClickPolicy.ContextMenu,
            LeadSeconds = 30,
            LeadTimeInSeconds = true,
            SnoozeSeconds = 120,
            SnoozeTimeInSeconds = true,
            IncludedResponseStatuses = ["Accepted", "Tentative"],
            ExcludedSubjectKeywords = ["Focus time", "OOF"],
            SelectedCalendarIds = ["calendar-2"],
            Theme = "Light",
            PlayReminderSound = false,
            ReminderSound = "Asterisk",
            ClockFormat = TimeFormatPolicy.TwelveHour,
            CustomReminderSoundName = "focus-chime.wav",
            PrivacyMode = true,
            PauseUntil = DateTimeOffset.Parse(
                "2026-07-14T15:30:00Z",
                System.Globalization.CultureInfo.InvariantCulture),
        });
        try
        {
            await store.SaveAsync(expected);

            var actual = await store.LoadAsync();

            Assert.Equal(
                System.Text.Json.JsonSerializer.Serialize(expected),
                System.Text.Json.JsonSerializer.Serialize(actual));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Save_ReturnsNormalizedSettingsForCommitAfterPersistence()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "outlook-reminder-tests",
            Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));

        try
        {
            var actual = await store.SaveAsync(
                new AppSettings { LeadMinutes = 120 });

            Assert.Equal(60, actual.LeadMinutes);
            Assert.NotNull(await store.LoadAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Save_FailureDoesNotCommitTheReturnedState()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "outlook-reminder-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var blockedParent = Path.Combine(directory, "not-a-directory");
        await File.WriteAllTextAsync(blockedParent, "blocked");
        var store = new SettingsStore(
            Path.Combine(blockedParent, "settings.json"));
        var current = AppSettings.Normalize(
            new AppSettings { PauseIndefinitely = false });

        try
        {
            await Assert.ThrowsAsync<IOException>(async () =>
            {
                current = await store.SaveAsync(
                    current with { PauseIndefinitely = true });
            });

            Assert.False(current.PauseIndefinitely);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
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
            Assert.False(actual.AutomaticUpgrades);
            Assert.Null(actual.CustomReminderSoundName);
            Assert.True(actual.ShowOnAllScreens);
            Assert.False(actual.IgnoreEventsWithoutMeetingLink);
            Assert.Equal(
                ["OOO", "OOF"],
                actual.ExcludedSubjectKeywords ?? []);
            Assert.Equal(
                TrayClickPolicy.NextMeeting,
                actual.TrayClickAction);
            Assert.Equal(
                TimeFormatPolicy.TwentyFourHour,
                actual.ClockFormat);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAndLoad_PreservesExplicitlyEmptySubjectExclusions()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "outlook-reminder-tests",
            Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(Path.Combine(directory, "settings.json"));
        try
        {
            await store.SaveAsync(
                new AppSettings { ExcludedSubjectKeywords = [] });

            Assert.Empty(
                (await store.LoadAsync()).ExcludedSubjectKeywords ?? ["unexpected"]);
        }
        finally
        {
            if (Directory.Exists(directory))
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

    [Fact]
    public void Normalize_AutomaticUpgradesRequireAutomaticChecks()
    {
        var settings = AppSettings.Normalize(new AppSettings
        {
            AutomaticUpdateChecks = false,
            AutomaticUpgrades = true,
        });

        Assert.True(settings.AutomaticUpdateChecks);
        Assert.True(settings.AutomaticUpgrades);
    }

    [Fact]
    public void Normalize_MigratesLegacyLeadAndAddsNewDefaults()
    {
        var migrated = AppSettings.Normalize(new AppSettings
        {
            LeadMinutes = 2,
            LeadSeconds = null,
            CalendarLookAheadHours = 0,
            UpcomingMeetingCount = 0,
            SnoozeSeconds = 0,
        });

        Assert.Equal(120, AppSettings.EffectiveLeadSeconds(migrated));
        Assert.Equal(48, migrated.CalendarLookAheadHours);
        Assert.Equal(10, migrated.UpcomingMeetingCount);
        Assert.Equal(60, AppSettings.EffectiveSnoozeSeconds(migrated));
    }

    [Fact]
    public void EffectiveDuration_UsesCanonicalSecondsAndUnitEquivalence()
    {
        var minutes = new AppSettings { LeadSeconds = 60, LeadTimeInSeconds = false };
        var seconds = new AppSettings { LeadSeconds = 60, LeadTimeInSeconds = true };
        var thirtySeconds = new AppSettings { LeadSeconds = 30, LeadTimeInSeconds = true };

        Assert.False(AppSettings.LeadTimeChanged(minutes, seconds));
        Assert.True(AppSettings.LeadTimeChanged(minutes, thirtySeconds));
    }

    [Fact]
    public void CalendarRange_UsesConfiguredLookAhead()
    {
        var now = DateTimeOffset.UtcNow;
        var end = AppSettings.CalendarLookAheadEnd(
            now,
            new AppSettings { CalendarLookAheadHours = 72 });

        Assert.Equal(now.AddHours(72), end);
    }

    [Theory]
    [InlineData("30", true, true, true, 30)]
    [InlineData("0.5", false, true, true, 30)]
    [InlineData("1.25", false, true, true, 75)]
    [InlineData("0.01", false, true, false, 0)]
    [InlineData("0", true, false, false, 0)]
    [InlineData("3601", true, true, false, 0)]
    public void DurationInput_ValidatesExactSeconds(
        string input,
        bool inSeconds,
        bool allowZero,
        bool expected,
        int expectedSeconds)
    {
        var success = SettingsInput.TryReadDurationSeconds(
            input,
            inSeconds,
            allowZero,
            System.Globalization.CultureInfo.InvariantCulture,
            out var seconds);

        Assert.Equal(expected, success);
        Assert.Equal(expectedSeconds, success ? seconds : 0);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData("50", true)]
    [InlineData("51", false)]
    [InlineData("1.5", false)]
    public void IntegerInput_UsesDocumentedBounds(string input, bool expected) =>
        Assert.Equal(
            expected,
            SettingsInput.TryReadBoundedInteger(
                input,
                1,
                50,
                System.Globalization.CultureInfo.InvariantCulture,
                out _));
}
