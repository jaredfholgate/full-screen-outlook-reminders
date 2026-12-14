using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ReminderBehaviorTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 7, 14, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Snooze_UsesNextStrictlyFutureBoundary()
    {
        Assert.Equal(
            Now.AddMinutes(1),
            SnoozePolicy.GetNextWake(Now.AddMinutes(3), Now));
        Assert.Equal(
            Now.AddSeconds(20),
            SnoozePolicy.GetNextWake(Now.AddMinutes(3).AddSeconds(20), Now));
    }

    [Fact]
    public void Snooze_UsesConfiguredIntervalAndFinalMinuteFloor()
    {
        Assert.Equal(
            Now.AddMinutes(1).AddSeconds(20),
            SnoozePolicy.GetNextWake(
                Now.AddMinutes(5).AddSeconds(20),
                Now,
                intervalSeconds: 120));
        Assert.Equal(
            Now.AddSeconds(20),
            SnoozePolicy.GetNextWake(
                Now.AddMinutes(1).AddSeconds(20),
                Now,
                intervalSeconds: 120));
        Assert.Equal(
            Now.AddSeconds(15),
            SnoozePolicy.GetNextWake(
                Now.AddMinutes(1).AddSeconds(15),
                Now,
                intervalSeconds: 30));
    }

    [Fact]
    public void ReminderPolicy_SupportsThirtySecondLeadTime()
    {
        var meeting = Event("meeting", Now.AddSeconds(30));

        Assert.Same(
            meeting,
            Assert.Single(ReminderPolicy.GetDue(
                [meeting],
                Now,
                TimeSpan.FromSeconds(30),
                new HashSet<string>())));
        Assert.Empty(ReminderPolicy.GetDue(
            [meeting],
            Now,
            TimeSpan.FromSeconds(29),
            new HashSet<string>()));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(59)]
    [InlineData(0)]
    public void Snooze_DisablesAtOneMinuteOrLess(int seconds) =>
        Assert.Null(SnoozePolicy.GetNextWake(Now.AddSeconds(seconds), Now));

    [Fact]
    public void Upcoming_ReturnsNearestTenAndFiltersNoLinkWhenEnabled()
    {
        var events = Enumerable.Range(0, 12)
            .Select(index => Event(index.ToString(), Now.AddMinutes(12 - index)) with
            {
                JoinUrl = index == 11 ? null : "https://teams.microsoft.com/meet/test",
            })
            .Reverse()
            .ToArray();

        var actual = UpcomingMeetingPolicy.GetUpcoming(
            events,
            Now,
            ignoreEventsWithoutMeetingLink: true);

        Assert.Equal(10, actual.Count);
        Assert.True(actual.Zip(actual.Skip(1), (left, right) => left.Start <= right.Start).All(x => x));
    }

    [Fact]
    public void Upcoming_AllowsNoLinkByDefault()
    {
        var withoutLink = Event("meeting", Now.AddMinutes(1));

        Assert.Same(
            withoutLink,
            Assert.Single(UpcomingMeetingPolicy.GetUpcoming([withoutLink], Now)));
    }

    [Fact]
    public void Upcoming_UsesRequestedCount()
    {
        var events = Enumerable.Range(1, 20)
            .Select(index => Event(index.ToString(), Now.AddMinutes(index)))
            .Reverse();

        var actual = UpcomingMeetingPolicy.GetUpcoming(events, Now, limit: 3);

        Assert.Equal(3, actual.Count);
        Assert.Equal(1, actual[0].Start.Minute - Now.Minute);
    }

    [Fact]
    public void ReminderPolicy_FiltersInvalidOrMissingLinkOnlyWhenEnabled()
    {
        var withoutLink = Event("meeting", Now.AddSeconds(30));

        Assert.Single(ReminderPolicy.GetDue(
            [withoutLink],
            Now,
            TimeSpan.FromMinutes(1),
            new HashSet<string>()));
        Assert.Empty(ReminderPolicy.GetDue(
            [withoutLink],
            Now,
            TimeSpan.FromMinutes(1),
            new HashSet<string>(),
            ignoreEventsWithoutMeetingLink: true));
        Assert.Single(ReminderPolicy.GetDue(
            [withoutLink with { JoinUrl = "https://teams.microsoft.com/meet/test" }],
            Now,
            TimeSpan.FromMinutes(1),
            new HashSet<string>(),
            ignoreEventsWithoutMeetingLink: true));
    }

    [Fact]
    public void ReminderQueue_AllowsDismissedEventToBeManuallyPreviewedAgain()
    {
        var meeting = Event("meeting", Now.AddMinutes(10));
        var queue = new ReminderWindowQueue();

        Assert.True(queue.TryEnqueue(meeting));
        Assert.True(queue.TryActivateNext(out _));
        queue.CompleteActive();
        Assert.True(queue.TryEnqueue(meeting));
    }

    [Fact]
    public void ReminderQueue_DeduplicatesQueuedAndActiveOccurrence()
    {
        var meeting = Event("meeting", Now.AddMinutes(10));
        var queue = new ReminderWindowQueue();

        Assert.True(queue.TryEnqueue(meeting));
        Assert.False(queue.TryEnqueue(meeting));
        Assert.True(queue.TryActivateNext(out _));
        Assert.False(queue.TryEnqueue(meeting));
    }

    [Fact]
    public void DisplayPolicy_DefaultsToEveryScreenAndSupportsPrimaryOnly()
    {
        var displays = new[]
        {
            new DisplayBounds("secondary", -1920, 0, 1920, 1080, false),
            new DisplayBounds("primary", 0, 0, 1920, 1080, true),
        };

        Assert.Equal(2, ReminderDisplayPolicy.Select(displays, true).Count);
        Assert.Equal(
            "primary",
            Assert.Single(ReminderDisplayPolicy.Select(displays, false)).DeviceName);
    }

    [Fact]
    public void UpdateInstallPolicy_RejectsWorktreeExecutable()
    {
        var local = @"C:\Users\test\AppData\Local";

        Assert.True(UpdateInstallPolicy.IsExpectedInstallPath(
            @"C:\Users\test\AppData\Local\Programs\FullScreenOutlookReminders\FullScreenOutlookReminders.exe",
            local));
        Assert.False(UpdateInstallPolicy.IsExpectedInstallPath(
            @"Q:\repo\artifacts\FullScreenOutlookReminders.exe",
            local));
    }

    private static CalendarEvent Event(string id, DateTimeOffset start) =>
        new(
            id,
            id,
            start,
            start.AddMinutes(30),
            false,
            false,
            "Accepted",
            null,
            null,
            null);
}
