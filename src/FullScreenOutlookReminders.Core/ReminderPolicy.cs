namespace FullScreenOutlookReminders.Core;

public static class ReminderPolicy
{
    public static TimeSpan LateDisplayGrace { get; } = TimeSpan.FromSeconds(30);

    public static IReadOnlyList<CalendarEvent> GetDue(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now,
        TimeSpan leadTime,
        IReadOnlySet<string> remindedHashes,
        bool ignoreEventsWithoutMeetingLink = false,
        IReadOnlyCollection<string>? includedResponseStatuses = null,
        IReadOnlyCollection<string>? excludedSubjectKeywords = null)
    {
        var remindAtOrAfter = now - LateDisplayGrace;
        var reminderHorizon = now + leadTime;

        return events
            .Where(evt =>
                MeetingEligibility.IsEligible(
                    evt,
                    includedResponseStatuses,
                    ignoreEventsWithoutMeetingLink,
                    excludedSubjectKeywords) &&
                evt.End > evt.Start &&
                evt.Start >= remindAtOrAfter &&
                evt.Start <= reminderHorizon &&
                !remindedHashes.Contains(ReminderMarkerStore.Hash(EventKey(evt))))
            .DistinctBy(EventKey, StringComparer.Ordinal)
            .OrderBy(evt => evt.Start)
            .ThenBy(evt => evt.Subject, StringComparer.Ordinal)
            .ToArray();
    }

    public static string EventKey(CalendarEvent calendarEvent) =>
        $"{(calendarEvent.CalendarId is null ? "primary:" : "calendar:" + calendarEvent.CalendarId)}|" +
        $"{calendarEvent.Id}|{calendarEvent.Start.UtcDateTime:O}";

    public static string FormatCountdown(DateTimeOffset start, DateTimeOffset now)
    {
        var remaining = start > now ? start - now : TimeSpan.Zero;
        var total = (int)Math.Ceiling(remaining.TotalSeconds);
        var hours = total / 3600;
        var minutes = total % 3600 / 60;
        var seconds = total % 60;
        return hours > 0
            ? $"{hours:00}:{minutes:00}:{seconds:00}"
            : $"{minutes:00}:{seconds:00}";
    }
}
