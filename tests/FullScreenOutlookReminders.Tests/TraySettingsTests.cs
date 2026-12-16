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
        var policy = new TrayHoverPolicy(TimeSpan.FromMilliseconds(350));

        Assert.False(policy.ShouldClose(false, false, Now));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(349)));
        Assert.True(policy.ShouldClose(false, false, Now.AddMilliseconds(350)));
    }

    [Fact]
    public void TrayHover_ReentryResetsCloseDelay()
    {
        var policy = new TrayHoverPolicy(TimeSpan.FromMilliseconds(350));

        Assert.False(policy.ShouldClose(false, false, Now));
        Assert.False(policy.ShouldClose(true, false, Now.AddMilliseconds(300)));
        Assert.False(policy.ShouldClose(false, false, Now.AddMilliseconds(400)));
        Assert.True(policy.ShouldClose(false, false, Now.AddMilliseconds(750)));
    }

    [Fact]
    public void TrayHover_FlyoutOrIconKeepsFlyoutOpen()
    {
        var policy = new TrayHoverPolicy(TimeSpan.FromMilliseconds(350));

        Assert.False(policy.ShouldClose(true, false, Now.AddSeconds(1)));
        Assert.False(policy.ShouldClose(false, true, Now.AddSeconds(2)));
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
