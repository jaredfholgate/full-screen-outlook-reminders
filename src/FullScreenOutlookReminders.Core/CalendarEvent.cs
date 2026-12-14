namespace FullScreenOutlookReminders.Core;

public sealed record CalendarEvent(
    string Id,
    string Subject,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool IsAllDay,
    bool IsCancelled,
    string ResponseStatus,
    string? Location,
    string? Organizer,
    string? JoinUrl,
    string? OutlookWebLink = null,
    bool IsOrganizer = false,
    string? CalendarId = null,
    string? CalendarName = null);

public sealed record OutlookCalendarInfo(
    string Id,
    string Name,
    bool IsDefault,
    string? Owner);

public sealed record CalendarFetchResult(
    IReadOnlyList<CalendarEvent> Events,
    IReadOnlyList<string> FailedCalendars);

public sealed record OutlookAccountInfo(
    string DisplayName,
    string EmailAddress);
