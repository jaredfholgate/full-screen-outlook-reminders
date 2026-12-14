using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ReminderPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 14, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GetDue_ReturnsOnlyActionableEventsInsideLeadWindow()
    {
        var due = Event("due", Now.AddSeconds(45));
        var later = Event("later", Now.AddMinutes(2));
        var events = new[]
        {
            Event("late", Now.AddMinutes(-31)),
            Event("all-day", Now.AddSeconds(30)) with { IsAllDay = true },
            Event("cancelled", Now.AddSeconds(30)) with { IsCancelled = true },
            Event("declined", Now.AddSeconds(30)) with { ResponseStatus = "Declined" },
            later,
            due,
        };

        var actual = ReminderPolicy.GetDue(
            events,
            Now,
            TimeSpan.FromMinutes(1),
            new HashSet<string>());

        Assert.Same(due, Assert.Single(actual));
    }

    [Fact]
    public void GetDue_ExcludesReminderAlreadyStoredAsHash()
    {
        var due = Event("due", Now.AddSeconds(20));
        var marked = new HashSet<string>
        {
            ReminderMarkerStore.Hash(ReminderPolicy.EventKey(due)),
        };

        var actual = ReminderPolicy.GetDue(
            [due],
            Now,
            TimeSpan.FromMinutes(1),
            marked);

        Assert.Empty(actual);
    }

    [Fact]
    public void GetDue_DeduplicatesRepeatedOccurrence()
    {
        var due = Event("due", Now.AddSeconds(20));

        var actual = ReminderPolicy.GetDue(
            [due, due],
            Now,
            TimeSpan.FromMinutes(1),
            new HashSet<string>());

        Assert.Single(actual);
    }

    [Fact]
    public void GetDue_AllowsShortWakeGraceButNeverOldMeetings()
    {
        var justStarted = Event("started", Now.AddSeconds(-10));
        var stale = Event("stale", Now.AddSeconds(-31));

        Assert.Same(
            justStarted,
            Assert.Single(ReminderPolicy.GetDue(
                [justStarted, stale],
                Now,
                TimeSpan.Zero,
                new HashSet<string>())));
    }

    [Theory]
    [InlineData(90, "01:30")]
    [InlineData(1, "00:01")]
    [InlineData(0, "00:00")]
    [InlineData(-10, "00:00")]
    public void FormatCountdown_ClampsAtZero(int seconds, string expected) =>
        Assert.Equal(expected, ReminderPolicy.FormatCountdown(Now.AddSeconds(seconds), Now));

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
