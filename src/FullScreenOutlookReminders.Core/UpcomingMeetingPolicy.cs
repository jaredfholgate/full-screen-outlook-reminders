namespace FullScreenOutlookReminders.Core;

public static class UpcomingMeetingPolicy
{
    public static IReadOnlyList<CalendarEvent> GetUpcoming(
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now,
        int limit = 10,
        bool ignoreEventsWithoutMeetingLink = false,
        IReadOnlyCollection<string>? includedResponseStatuses = null,
        bool includeInProgress = false,
        IReadOnlyCollection<string>? excludedSubjectKeywords = null)
    {
        if (limit <= 0) return [];
        return events
            .Where(calendarEvent =>
                (includeInProgress
                    ? calendarEvent.End > now
                    : calendarEvent.Start > now) &&
                calendarEvent.End > calendarEvent.Start &&
                MeetingEligibility.IsEligible(
                    calendarEvent,
                    includedResponseStatuses,
                    ignoreEventsWithoutMeetingLink,
                    excludedSubjectKeywords))
            .DistinctBy(ReminderPolicy.EventKey, StringComparer.Ordinal)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Subject, StringComparer.Ordinal)
            .Take(limit)
            .ToArray();
    }
}
