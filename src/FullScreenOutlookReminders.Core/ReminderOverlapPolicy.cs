namespace FullScreenOutlookReminders.Core;

public static class ReminderOverlapPolicy
{
    public static bool Overlaps(CalendarEvent left, CalendarEvent right) =>
        ReminderPolicy.EventKey(left) != ReminderPolicy.EventKey(right) &&
        left.Start < right.End &&
        right.Start < left.End;

    public static IReadOnlyList<CalendarEvent> GetGroup(
        IEnumerable<CalendarEvent> events,
        CalendarEvent selected,
        DateTimeOffset now,
        bool ignoreEventsWithoutMeetingLink,
        IReadOnlyCollection<string>? includedResponseStatuses,
        IReadOnlyCollection<string>? excludedSubjectKeywords = null)
    {
        var group = events
            .Where(candidate =>
                ReminderPolicy.EventKey(candidate) == ReminderPolicy.EventKey(selected) ||
                (candidate.End > now &&
                 MeetingEligibility.IsEligible(
                     candidate,
                     includedResponseStatuses,
                     ignoreEventsWithoutMeetingLink,
                     excludedSubjectKeywords) &&
                 Overlaps(selected, candidate)))
            .DistinctBy(ReminderPolicy.EventKey, StringComparer.Ordinal)
            .OrderBy(candidate => candidate.Start)
            .ThenBy(candidate => candidate.Subject, StringComparer.Ordinal)
            .ToList();
        if (group.All(candidate =>
                ReminderPolicy.EventKey(candidate) != ReminderPolicy.EventKey(selected)))
        {
            group.Add(selected);
            group.Sort((left, right) =>
                left.Start != right.Start
                    ? left.Start.CompareTo(right.Start)
                    : StringComparer.Ordinal.Compare(left.Subject, right.Subject));
        }
        return group;
    }
}
