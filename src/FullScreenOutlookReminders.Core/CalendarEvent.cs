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
    string? CalendarName = null,
    string? CalendarColor = null,
    string? CategoryColor = null);

public sealed record OutlookCalendarInfo(
    string Id,
    string Name,
    bool IsDefault,
    string? Owner,
    string? Color = null);

public sealed record CalendarFetchResult(
    IReadOnlyList<CalendarEvent> Events,
    IReadOnlyList<string> FailedCalendars);

public sealed record OutlookAccountInfo(
    string DisplayName,
    string EmailAddress);

public sealed record TrayFlyoutBounds(
    int Left,
    int Top,
    int Width,
    int Height,
    uint Dpi);
