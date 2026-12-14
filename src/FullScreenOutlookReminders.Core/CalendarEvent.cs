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
    string? JoinUrl);
