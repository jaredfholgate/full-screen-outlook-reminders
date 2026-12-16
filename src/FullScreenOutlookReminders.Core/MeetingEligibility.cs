namespace FullScreenOutlookReminders.Core;

public static class ResponseStatusPolicy
{
    public static string[] All { get; } =
        ["Accepted", "Tentative", "NotResponded", "Declined", "Other"];

    public static string[] Normalize(
        IEnumerable<string>? statuses,
        bool legacyShowAll = false)
    {
        if (statuses is null)
            return legacyShowAll ? [.. All] : ["Accepted"];
        return statuses
            .Select(value => All.FirstOrDefault(
                category => category.Equals(value, StringComparison.OrdinalIgnoreCase)))
            .Where(value => value is not null)
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    public static string Category(CalendarEvent calendarEvent)
    {
        if (calendarEvent.IsOrganizer ||
            calendarEvent.ResponseStatus.Equals("Organizer", StringComparison.OrdinalIgnoreCase) ||
            calendarEvent.ResponseStatus.Equals("Accepted", StringComparison.OrdinalIgnoreCase))
        {
            return "Accepted";
        }
        if (calendarEvent.ResponseStatus.Equals(
                "TentativelyAccepted",
                StringComparison.OrdinalIgnoreCase) ||
            calendarEvent.ResponseStatus.Equals(
                "Tentative",
                StringComparison.OrdinalIgnoreCase))
        {
            return "Tentative";
        }
        if (calendarEvent.ResponseStatus.Equals(
                "NotResponded",
                StringComparison.OrdinalIgnoreCase) ||
            calendarEvent.ResponseStatus.Equals(
                "None",
                StringComparison.OrdinalIgnoreCase) ||
            calendarEvent.ResponseStatus.Equals(
                "NotAccepted",
                StringComparison.OrdinalIgnoreCase))
        {
            return "NotResponded";
        }
        return calendarEvent.ResponseStatus.Equals(
            "Declined",
            StringComparison.OrdinalIgnoreCase)
            ? "Declined"
            : "Other";
    }
}

public static class MeetingEligibility
{
    public static bool IsEligible(
        CalendarEvent calendarEvent,
        IReadOnlyCollection<string>? includedResponseStatuses,
        bool ignoreEventsWithoutMeetingLink,
        IReadOnlyCollection<string>? excludedSubjectKeywords = null)
    {
        if (calendarEvent.IsAllDay ||
            calendarEvent.IsCancelled ||
            SubjectExclusionPolicy.IsExcluded(
                calendarEvent.Subject,
                excludedSubjectKeywords) ||
            (ignoreEventsWithoutMeetingLink &&
             !JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl)))
        {
            return false;
        }
        var included = ResponseStatusPolicy.Normalize(includedResponseStatuses);
        return included.Contains(
            ResponseStatusPolicy.Category(calendarEvent),
            StringComparer.Ordinal);
    }
}
