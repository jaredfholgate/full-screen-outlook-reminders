namespace FullScreenOutlookReminders.Core;

public static class TrayClickPolicy
{
    public const string NextMeeting = "NextMeeting";
    public const string NextOrCurrentMeeting = "NextOrCurrentMeeting";
    public const string Settings = "Settings";
    public const string ContextMenu = "ContextMenu";
    public const string Flyout = "Flyout";

    public static IReadOnlyList<(string Value, string Label)> Choices { get; } =
    [
        (NextMeeting, "Show full screen next meeting"),
        (NextOrCurrentMeeting, "Show full screen next or current meeting"),
        (Settings, "Show settings dialog"),
        (ContextMenu, "Show context menu"),
        (Flyout, "Show upcoming meetings flyout"),
    ];

    public static string Normalize(string? value) =>
        Choices.Any(choice => choice.Value.Equals(
            value,
            StringComparison.OrdinalIgnoreCase))
            ? Choices.First(choice => choice.Value.Equals(
                value,
                StringComparison.OrdinalIgnoreCase)).Value
            : NextMeeting;

    public static CalendarEvent? SelectMeeting(
        string? action,
        IEnumerable<CalendarEvent> events,
        DateTimeOffset now) =>
        Normalize(action) switch
        {
            NextMeeting => events.FirstOrDefault(calendarEvent =>
                calendarEvent.Start > now &&
                calendarEvent.End > calendarEvent.Start),
            NextOrCurrentMeeting => events.FirstOrDefault(calendarEvent =>
                calendarEvent.End > now &&
                calendarEvent.End > calendarEvent.Start),
            _ => null,
        };

    public static bool ShowsSettings(string? action) =>
        Normalize(action) == Settings;

    public static bool ShowsContextMenu(string? action) =>
        Normalize(action) == ContextMenu;

    public static bool ShowsFlyout(string? action) =>
        Normalize(action) == Flyout;
}
