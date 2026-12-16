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
    [InlineData(TrayClickPolicy.NextMeeting, false, false)]
    public void TrayClick_SettingsAndMenuActionsDoNotChooseMeeting(
        string action,
        bool showsSettings,
        bool showsContextMenu)
    {
        Assert.Equal(showsSettings, TrayClickPolicy.ShowsSettings(action));
        Assert.Equal(showsContextMenu, TrayClickPolicy.ShowsContextMenu(action));
        Assert.Null(TrayClickPolicy.SelectMeeting(action, [], Now));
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
