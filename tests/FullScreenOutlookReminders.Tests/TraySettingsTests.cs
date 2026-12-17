using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class TraySettingsTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TrayClick_DefaultsAndNormalizesToNextMeeting()
    {
        Assert.Equal(TrayClickPolicy.NextMeeting, TrayClickPolicy.Normalize(null));
        Assert.Equal(
            TrayClickPolicy.NextMeeting,
            AppSettings.Normalize(new AppSettings
            {
                TrayClickAction = "unknown",
            }).TrayClickAction);
    }

    [Fact]
    public void TrayClick_NextMeetingSkipsInProgressMeeting()
    {
        var current = Event("current", Now.AddMinutes(-5), Now.AddMinutes(5));
        var next = Event("next", Now.AddMinutes(10), Now.AddMinutes(40));

        Assert.Same(
            next,
            TrayClickPolicy.SelectMeeting(
                TrayClickPolicy.NextMeeting,
                [current, next],
                Now));
    }

    [Fact]
    public void TrayClick_NextOrCurrentPrefersCurrentMeeting()
    {
        var current = Event("current", Now.AddMinutes(-5), Now.AddMinutes(5));
        var next = Event("next", Now.AddMinutes(10), Now.AddMinutes(40));

        Assert.Same(
            current,
            TrayClickPolicy.SelectMeeting(
                TrayClickPolicy.NextOrCurrentMeeting,
                [current, next],
                Now));
    }

    [Fact]
    public void TrayClick_NextOrCurrentUsesNextAfterCurrentEnds()
    {
        var ended = Event("ended", Now.AddMinutes(-30), Now);
        var next = Event("next", Now.AddMinutes(10), Now.AddMinutes(40));

        Assert.Same(
            next,
            TrayClickPolicy.SelectMeeting(
                TrayClickPolicy.NextOrCurrentMeeting,
                [ended, next],
                Now));
    }

    [Theory]
    [InlineData(TrayClickPolicy.Settings, true, false)]
    [InlineData(TrayClickPolicy.ContextMenu, false, true)]
    [InlineData(TrayClickPolicy.Flyout, false, false)]
    [InlineData(TrayClickPolicy.NextMeeting, false, false)]
    public void TrayClick_SettingsAndMenuActionsDoNotChooseMeeting(
        string action,
        bool showsSettings,
        bool showsContextMenu)
    {
        Assert.Equal(showsSettings, TrayClickPolicy.ShowsSettings(action));
        Assert.Equal(showsContextMenu, TrayClickPolicy.ShowsContextMenu(action));
        Assert.Null(TrayClickPolicy.SelectMeeting(action, [], Now));
        Assert.Equal(
            action == TrayClickPolicy.Flyout,
            TrayClickPolicy.ShowsFlyout(action));
    }

    [Fact]
    public void TrayClick_FlyoutChoiceIsStable()
    {
        Assert.Equal(
            TrayClickPolicy.Flyout,
            TrayClickPolicy.Normalize("Flyout"));
        Assert.Contains(
            TrayClickPolicy.Choices,
            choice => choice.Value == TrayClickPolicy.Flyout &&
                choice.Label == "Show upcoming meetings flyout");
    }

    [Fact]
    public void TrayHover_ClosesAfterPointerLeavesBothAreas()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldClose(false, false, Now));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(499)));
        Assert.True(policy.ShouldClose(false, false, Now.AddMilliseconds(500)));
    }

    [Fact]
    public void TrayHover_ReentryResetsCloseDelay()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldClose(false, false, Now));
        Assert.False(policy.ShouldClose(true, false, Now.AddMilliseconds(300)));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(400)));
        Assert.True(policy.ShouldClose(false, false, Now.AddMilliseconds(900)));
    }

    [Fact]
    public void TrayHover_FlyoutOrIconKeepsFlyoutOpen()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldClose(true, false, Now.AddSeconds(1)));
        Assert.False(policy.ShouldClose(false, true, Now.AddSeconds(2)));
    }

    [Fact]
    public void TrayHover_GapAllowsPointerToReachFlyout()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldClose(true, false, Now));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(100)));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(400)));
        Assert.False(policy.ShouldClose(false, true, Now.AddMilliseconds(450)));
        Assert.False(policy.ShouldClose(false, true, Now.AddSeconds(5)));
    }

    [Fact]
    public void TrayHover_PinnedFlyoutDoesNotClose()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldClose(
            false,
            false,
            Now.AddSeconds(10),
            isPinned: true));
        Assert.False(policy.ShouldClose(
            false,
            false,
            Now.AddSeconds(11)));
        Assert.True(policy.ShouldClose(
            false,
            false,
            Now.AddSeconds(11.5)));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TrayHover_ContextMenuAndMeetingActionsRespectPin(
        bool isPinned,
        bool shouldDismiss)
    {
        Assert.Equal(
            shouldDismiss,
            TrayHoverPolicy.ShouldDismissAfterAction(isPinned));
    }

    [Fact]
    public void TrayHover_DelaysOpenUntilPointerStaysOnIcon()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldOpen(true, Now));
        Assert.False(policy.ShouldOpen(true, Now.AddMilliseconds(699)));
        Assert.True(policy.ShouldOpen(true, Now.AddMilliseconds(700)));
    }

    [Fact]
    public void TrayHover_LeavingBeforeDelayRestartsOpenDelay()
    {
        var policy = new TrayHoverPolicy(
            TimeSpan.FromMilliseconds(700),
            TimeSpan.FromMilliseconds(500));

        Assert.False(policy.ShouldOpen(true, Now));
        Assert.False(policy.ShouldOpen(false, Now.AddMilliseconds(600)));
        Assert.False(policy.ShouldOpen(true, Now.AddMilliseconds(800)));
        Assert.True(policy.ShouldOpen(true, Now.AddMilliseconds(1500)));
    }

    [Fact]
    public void TrayFlyoutPlacement_BottomTaskbarNeverCoversIcon()
    {
        var screen = new TrayFlyoutRect(0, 0, 1920, 1080);
        var workingArea = new TrayFlyoutRect(0, 0, 1920, 1032);

        var position = TrayFlyoutPlacement.Place(
            new TrayFlyoutPoint(1720, 1056),
            width: 360,
            height: 240,
            iconRadius: 24,
            gap: 8,
            screen,
            workingArea);

        Assert.Equal(1540, position.X);
        Assert.Equal(784, position.Y);
        Assert.True(position.Y + 240 <= 1056 - 24 - 8);
    }

    [Fact]
    public void TrayFlyoutPlacement_UsesDpiScaledPixelSizeAndWorkingArea()
    {
        var position = TrayFlyoutPlacement.Place(
            new TrayFlyoutPoint(2876, 2112),
            width: 540,
            height: 360,
            iconRadius: 24,
            gap: 8,
            new TrayFlyoutRect(1920, 0, 3840, 2160),
            new TrayFlyoutRect(1920, 0, 3840, 2088));

        Assert.Equal(2606, position.X);
        Assert.Equal(1720, position.Y);
        Assert.InRange(position.X, 1920, 3840 - 540);
        Assert.InRange(position.Y, 0, 2088 - 360);
    }

    [Fact]
    public void TrayFlyoutPlacement_HandlesSideTaskbar()
    {
        var position = TrayFlyoutPlacement.Place(
            new TrayFlyoutPoint(1890, 540),
            width: 360,
            height: 240,
            iconRadius: 16,
            gap: 8,
            new TrayFlyoutRect(0, 0, 1920, 1080),
            new TrayFlyoutRect(0, 0, 1860, 1080));

        Assert.Equal(1500, position.X);
        Assert.Equal(420, position.Y);
        Assert.True(position.X + 360 <= 1890 - 16 - 8);
    }

    [Fact]
    public void TrayFlyoutBounds_RestoreClampsToNewWorkingArea()
    {
        var restored = TrayFlyoutBoundsPolicy.Restore(
            new TrayFlyoutBounds(2000, 1200, 500, 400, 96),
            new TrayFlyoutRect(0, 0, 1366, 768),
            96);

        Assert.Equal(new TrayFlyoutBounds(866, 368, 500, 400, 96), restored);
    }

    [Fact]
    public void TrayFlyoutBounds_RestoreScalesSizeForCurrentDpi()
    {
        var restored = TrayFlyoutBoundsPolicy.Restore(
            new TrayFlyoutBounds(100, 120, 360, 240, 96),
            new TrayFlyoutRect(0, 0, 1920, 1080),
            144);

        Assert.Equal(540, restored.Width);
        Assert.Equal(360, restored.Height);
        Assert.Equal(144u, restored.Dpi);
    }

    [Fact]
    public void TrayFlyoutBounds_RestoreFitsNarrowWorkingArea()
    {
        var restored = TrayFlyoutBoundsPolicy.Restore(
            new TrayFlyoutBounds(900, 0, 500, 400, 96),
            new TrayFlyoutRect(0, 0, 240, 160),
            96);

        Assert.Equal(new TrayFlyoutBounds(0, 0, 240, 160, 96), restored);
    }

    [Theory]
    [InlineData("Accepted", "Accepted", "✓", "#2F855A")]
    [InlineData("Tentative", "Tentative", "?", "#D69E2E")]
    [InlineData("None", "Not responded", "○", "#718096")]
    [InlineData("Declined", "Declined", "×", "#C53030")]
    public void TrayMeetingStyle_MapsVerifiedResponseFields(
        string response,
        string description,
        string glyph,
        string color)
    {
        var meeting = Event("response", Now, Now.AddMinutes(30)) with
        {
            ResponseStatus = response,
        };

        Assert.Equal(description, TrayMeetingStyle.StatusDescription(meeting));
        Assert.Equal(glyph, TrayMeetingStyle.StatusGlyph(meeting));
        Assert.Equal(color, TrayMeetingStyle.StatusColor(meeting));
    }

    [Fact]
    public void TrayMeetingStyle_UsesKnownCalendarPaletteOnly()
    {
        Assert.Equal(
            "#7BAAF7",
            TrayMeetingStyle.CalendarColor("LightBlue"));
        Assert.Null(TrayMeetingStyle.CalendarColor("category-red"));
    }

    [Fact]
    public void CategoryStyle_ResolvesFirstKnownCategoryCaseInsensitively()
    {
        var masterCategories = new Dictionary<string, string>
        {
            ["Important"] = "Preset0",
            ["Travel"] = "Preset7",
        };

        Assert.Equal(
            "#0078D7",
            OutlookCategoryPolicy.ResolveColor(
                ["Unknown", "travel"],
                masterCategories));
        Assert.Null(OutlookCategoryPolicy.ResolveColor(
            ["Unknown", "No color"],
            masterCategories));
    }

    [Theory]
    [InlineData("None", null)]
    [InlineData("Preset0", "#E74856")]
    [InlineData("preset12", "#7A7574")]
    [InlineData("PRESET24", "#750B1C")]
    [InlineData("Preset25", null)]
    public void CategoryStyle_MapsSupportedOutlookPresets(
        string preset,
        string? expected) =>
        Assert.Equal(expected, OutlookCategoryPolicy.PresetColor(preset));

    [Fact]
    public void TrayMeetingStyle_PrefersCategoryThenCalendarColour()
    {
        var meeting = Event("colour", Now, Now.AddMinutes(30)) with
        {
            CalendarColor = "LightBlue",
        };

        Assert.Equal(
            "#7BAAF7",
            TrayMeetingStyle.RowColor(meeting));
        Assert.Equal(
            "#E74856",
            TrayMeetingStyle.RowColor(meeting with
            {
                CategoryColor = "#E74856",
            }));
    }

    [Fact]
    public async Task TrayFlyoutStateStore_RoundTripsBounds()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "into-focus-flyout-tests",
            Guid.NewGuid().ToString("N"));
        var store = new TrayFlyoutStateStore(
            Path.Combine(directory, "tray-flyout.json"));
        var bounds = new TrayFlyoutBounds(120, 140, 480, 360, 120);
        try
        {
            await store.SaveAsync(bounds);

            Assert.Equal(bounds, await store.LoadAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void TransientStatus_ClearsOnlyLatestSuccessfulMessage()
    {
        Assert.True(TransientStatusPolicy.ShouldClear(
            success: true,
            messageRevision: 3,
            currentRevision: 3));
        Assert.False(TransientStatusPolicy.ShouldClear(
            success: true,
            messageRevision: 2,
            currentRevision: 3));
        Assert.False(TransientStatusPolicy.ShouldClear(
            success: false,
            messageRevision: 3,
            currentRevision: 3));
    }

    private static CalendarEvent Event(
        string id,
        DateTimeOffset start,
        DateTimeOffset end) =>
        new(
            id,
            id,
            start,
            end,
            false,
            false,
            "Accepted",
            null,
            null,
            "https://teams.microsoft.com/l/meetup-join/test");
}
