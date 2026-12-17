namespace FullScreenOutlookReminders.Core;

public static class TrayMeetingStyle
{
    public static string StatusGlyph(CalendarEvent calendarEvent) =>
        ResponseStatusPolicy.Category(calendarEvent) switch
        {
            "Tentative" => "?",
            "Accepted" => "✓",
            "NotResponded" => "○",
            "Declined" => "×",
            _ => "•",
        };

    public static string StatusDescription(CalendarEvent calendarEvent) =>
        ResponseStatusPolicy.Category(calendarEvent) switch
        {
            "Tentative" => "Tentative",
            "Accepted" => calendarEvent.IsOrganizer ? "Organizer" : "Accepted",
            "NotResponded" => "Not responded",
            "Declined" => "Declined",
            _ => "Other response",
        };

    public static string StatusColor(CalendarEvent calendarEvent) =>
        ResponseStatusPolicy.Category(calendarEvent) switch
        {
            "Tentative" => "#D69E2E",
            "Accepted" => "#2F855A",
            "NotResponded" => "#718096",
            "Declined" => "#C53030",
            _ => "#718096",
        };

    public static string? CalendarColor(string? outlookColor) =>
        outlookColor?.ToUpperInvariant() switch
        {
            "LIGHTBLUE" => "#7BAAF7",
            "LIGHTTEAL" => "#4FD1C5",
            "LIGHTGREEN" => "#68D391",
            "LIGHTGRAY" => "#A0AEC0",
            "LIGHTORANGE" => "#F6AD55",
            "LIGHTYELLOW" => "#F6E05E",
            "LIGHTPINK" => "#F687B3",
            "LIGHTBROWN" => "#C4A484",
            "LIGHTRED" => "#FC8181",
            _ => null,
        };

    public static string? RowColor(CalendarEvent calendarEvent) =>
        calendarEvent.CategoryColor ??
        CalendarColor(calendarEvent.CalendarColor);
}
