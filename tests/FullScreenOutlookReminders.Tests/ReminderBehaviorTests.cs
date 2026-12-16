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
    public void Upcoming_ExcludesCurrentWhileTrayModeRetainsItUntilEnd()
    {
        var current = Event("current", Now.AddMinutes(-5)) with
        {
            End = Now.AddMinutes(5),
        };
        var future = Event("future", Now.AddMinutes(10));

        Assert.Same(
            future,
            Assert.Single(
                UpcomingMeetingPolicy.GetUpcoming([current, future], Now)));
        Assert.Equal(
            [current, future],
            UpcomingMeetingPolicy.GetUpcoming(
                [current, future],
                Now,
                includeInProgress: true));
        Assert.Empty(UpcomingMeetingPolicy.GetUpcoming(
            [current with { End = Now }],
            Now,
            includeInProgress: true));
    }

    [Fact]
    public void Upcoming_UsesStrictStartAndEndBoundaries()
    {
        var now = Event("now", Now);
        var ended = Event("ended", Now.AddMinutes(-10)) with { End = Now };

        Assert.Empty(UpcomingMeetingPolicy.GetUpcoming([now, ended], Now));
        Assert.Same(
            now,
            Assert.Single(UpcomingMeetingPolicy.GetUpcoming(
                [now, ended],
                Now,
                includeInProgress: true)));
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

    [Theory]
    [InlineData("OOO - planning", true)]
    [InlineData("Follow up (oof)", true)]
    [InlineData("Focus time: project", true)]
    [InlineData("Proof review", false)]
    [InlineData("Roof inspection", false)]
    [InlineData("Focused time", false)]
    public void SubjectExclusions_MatchLiteralWordsAndPhrasesAtBoundaries(
        string subject,
        bool excluded)
    {
        Assert.Equal(
            excluded,
            SubjectExclusionPolicy.IsExcluded(
                subject,
                ["OOO", "OOF", "Focus time"]));
    }

    [Fact]
    public void SubjectExclusions_ParseCommaSeparatedReplacementList()
    {
        Assert.Equal(
            ["OOO", "Focus time", "leave"],
            SubjectExclusionPolicy.Parse(
                " OOO, Focus time, , leave, Leave "));
        Assert.Empty(SubjectExclusionPolicy.Parse(string.Empty));
    }

    [Fact]
    public void SubjectExclusions_FilterReminderAndTrayLists()
    {
        var excluded = Event("excluded", Now.AddSeconds(30)) with
        {
            Subject = "OOF - unavailable",
        };
        var included = Event("included", Now.AddSeconds(40)) with
        {
            Subject = "Proof read",
        };

        Assert.Same(
            included,
            Assert.Single(ReminderPolicy.GetDue(
                [excluded, included],
                Now,
                TimeSpan.FromMinutes(1),
                new HashSet<string>(),
                excludedSubjectKeywords: ["OOF"])));
        Assert.Same(
            included,
            Assert.Single(UpcomingMeetingPolicy.GetUpcoming(
                [excluded, included],
                Now,
                excludedSubjectKeywords: ["OOF"])));
        Assert.Equal(
            [excluded, included],
            UpcomingMeetingPolicy.GetUpcoming(
                [excluded, included],
                Now,
                excludedSubjectKeywords: []));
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
    public void ManualPreview_CloseDoesNotSuppressFutureAutomaticReminder()
    {
        var meeting = Event("meeting", Now.AddMinutes(10));
        var queue = new ReminderWindowQueue();

        Assert.True(queue.TryEnqueue(meeting, isManualPreview: true));
        Assert.True(queue.TryActivateNext(
            out _,
            out var wasManual,
            allowAutomatic: false));
        Assert.True(wasManual);
        queue.CompleteActive();

        Assert.False(ReminderClosePolicy.ShouldMarkShown(wasManual));
        Assert.True(queue.TryEnqueue(meeting));
        Assert.True(queue.TryActivateNext(
            out _,
            out var isAutomaticManual,
            allowAutomatic: true));
        Assert.False(isAutomaticManual);
        Assert.True(ReminderClosePolicy.ShouldMarkShown(isAutomaticManual));
    }

    [Fact]
    public void ManualPreview_UsesCloseSemantics()
    {
        Assert.Equal("Close", ReminderClosePolicy.ActionLabel(true));
        Assert.Equal("Press Esc to close", ReminderClosePolicy.EscapeHint(true));
        Assert.Equal("Dismiss", ReminderClosePolicy.ActionLabel(false));
        Assert.Equal("Press Esc to dismiss", ReminderClosePolicy.EscapeHint(false));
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
    public void ReminderQueue_AllowsManualPreviewButDefersAutomaticWhilePaused()
    {
        var firstAutomatic = Event("automatic-1", Now.AddMinutes(10));
        var secondAutomatic = Event("automatic-2", Now.AddMinutes(12));
        var manual = Event("manual", Now.AddMinutes(14));
        var queue = new ReminderWindowQueue();

        Assert.True(queue.TryEnqueue(firstAutomatic));
        Assert.True(queue.TryEnqueue(secondAutomatic));
        Assert.True(queue.TryEnqueue(manual, isManualPreview: true));
        Assert.True(queue.TryActivateNext(
            out var selected,
            out var isManual,
            allowAutomatic: false));
        Assert.Same(manual, selected);
        Assert.True(isManual);
        queue.CompleteActive();
        Assert.False(queue.TryActivateNext(
            out _,
            out _,
            allowAutomatic: false));
        Assert.True(queue.TryActivateNext(
            out selected,
            out isManual,
            allowAutomatic: true));
        Assert.Same(firstAutomatic, selected);
        Assert.False(isManual);
    }

    [Fact]
    public void ReminderQueue_PromotesQueuedAutomaticEventForManualPreview()
    {
        var meeting = Event("meeting", Now.AddMinutes(10));
        var queue = new ReminderWindowQueue();

        Assert.True(queue.TryEnqueue(meeting));
        Assert.True(queue.TryEnqueue(meeting, isManualPreview: true));
        Assert.True(queue.TryActivateNext(
            out var selected,
            out var isManual,
            allowAutomatic: false));
        Assert.Same(meeting, selected);
        Assert.True(isManual);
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
            @"C:\Users\test\AppData\Local\Programs\IntoFocus\IntoFocus.exe",
            local));
        Assert.False(UpdateInstallPolicy.IsExpectedInstallPath(
            @"Q:\repo\artifacts\IntoFocus.exe",
            local));
    }

    [Theory]
    [InlineData(true, false, true, false, false)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, false, true, false, true)]
    public void UpdateSafetyPolicy_AllowsOnlyIdleAutomaticInstall(
        bool activeReminder,
        bool signIn,
        bool calendarReady,
        bool imminentReminder,
        bool expected)
    {
        Assert.Equal(
            expected,
            UpdateSafetyPolicy.CanAutoInstall(
                activeReminder,
                signIn,
                calendarReady,
                imminentReminder));
    }

    [Fact]
    public void UpdateSafetyPolicy_DefersOnlyCurrentOrNearReminders()
    {
        var now = Now;

        Assert.True(UpdateSafetyPolicy.IsReminderImminent(
            now.AddMinutes(5),
            now.AddHours(1),
            now,
            TimeSpan.FromMinutes(5)));
        Assert.True(UpdateSafetyPolicy.IsReminderImminent(
            now.AddMinutes(-1),
            now.AddHours(1),
            now,
            TimeSpan.FromMinutes(5)));
        Assert.False(UpdateSafetyPolicy.IsReminderImminent(
            now.AddMinutes(6),
            now.AddHours(1),
            now,
            TimeSpan.FromMinutes(5)));
        Assert.False(UpdateSafetyPolicy.IsReminderImminent(
            now.AddMinutes(-10),
            now.AddMinutes(-1),
            now,
            TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void ReminderActionPolicy_UsesValidatedLinkOrExactOutlookItem()
    {
        var meeting = Event("meeting", Now.AddMinutes(10));

        Assert.Equal(
            ReminderPrimaryAction.JoinMeeting,
            ReminderActionPolicy.Select(meeting with
            {
                JoinUrl = "https://teams.microsoft.com/meet/test",
                OutlookWebLink = "https://outlook.office.com/calendar/item/123",
            }));
        Assert.Equal(
            ReminderPrimaryAction.OpenCalendarItem,
            ReminderActionPolicy.Select(meeting with
            {
                JoinUrl = null,
                OutlookWebLink = "https://outlook.office.com/calendar/item/123",
            }));
        Assert.Equal(
            ReminderPrimaryAction.OpenCalendarItem,
            ReminderActionPolicy.Select(meeting with
            {
                JoinUrl = "javascript:alert(1)",
                OutlookWebLink = "https://outlook.office.com/calendar/item/123",
            }));
        Assert.Equal(
            ReminderPrimaryAction.None,
            ReminderActionPolicy.Select(meeting with
            {
                JoinUrl = null,
                OutlookWebLink = "https://example.test/item",
            }));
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
