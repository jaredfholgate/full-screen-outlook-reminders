namespace FullScreenOutlookReminders.Core;

public static class UpcomingMeetingPolicy
{
    public static IReadOnlyList<CalendarEvent> GetUpcoming(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now,
        int limit = 10,
        bool ignoreEventsWithoutMeetingLink = false)
    {
        if (limit <= 0) return [];
        return events
            .Where(calendarEvent =>
                calendarEvent.Start >= now &&
                calendarEvent.End > calendarEvent.Start &&
                !calendarEvent.IsAllDay &&
                !calendarEvent.IsCancelled &&
                (!ignoreEventsWithoutMeetingLink ||
                 JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl)) &&
                !string.Equals(
                    calendarEvent.ResponseStatus,
                    "Declined",
                    StringComparison.OrdinalIgnoreCase))
            .DistinctBy(ReminderPolicy.EventKey, StringComparer.Ordinal)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Subject, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();
    }
}
