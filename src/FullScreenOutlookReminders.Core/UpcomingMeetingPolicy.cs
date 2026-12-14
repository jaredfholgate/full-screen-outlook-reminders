namespace FullScreenOutlookReminders.Core;

public static class UpcomingMeetingPolicy
{
    public static IReadOnlyList<CalendarEvent> GetUpcoming(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now,
        int limit = 10,
        bool ignoreEventsWithoutMeetingLink = false,
        IReadOnlyCollection<string>? includedResponseStatuses = null)
    {
        if (limit <= 0) return [];
        return events
            .Where(calendarEvent =>
                calendarEvent.Start >= now &&
                calendarEvent.End > calendarEvent.Start &&
                MeetingEligibility.IsEligible(
                    calendarEvent,
                    includedResponseStatuses,
                    ignoreEventsWithoutMeetingLink))
            .DistinctBy(ReminderPolicy.EventKey, StringComparer.Ordinal)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Subject, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();
    }
}
