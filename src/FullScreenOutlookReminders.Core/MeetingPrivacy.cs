namespace FullScreenOutlookReminders.Core;

public static class MeetingPrivacy
{
    public static string Subject(
        CalendarEvent calendarEvent,
        bool privacyMode,
        bool revealed) =>
        privacyMode && !revealed ? "Meeting reminder" : calendarEvent.Subject;

    public static string TrayLabel(
        CalendarEvent calendarEvent,
        bool privacyMode) =>
        $"{calendarEvent.Start.ToLocalTime():ddd h:mm tt}  " +
        (privacyMode ? "Meeting" : Truncate(calendarEvent.Subject));

    public static string Tooltip(
        CalendarEvent calendarEvent,
        bool privacyMode,
        bool revealed) =>
        privacyMode && !revealed
            ? calendarEvent.Start.ToLocalTime().ToString(
                "dddd, d MMMM · h:mm tt")
            : $"{calendarEvent.Subject}\n" +
              calendarEvent.Start.ToLocalTime().ToString(
                  "dddd, d MMMM · h:mm tt");

    private static string Truncate(string value) =>
        value.Length <= 60 ? value : value[..57] + "...";
}
