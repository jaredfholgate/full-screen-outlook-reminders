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
        bool privacyMode,
        string? clockFormat = null,
        bool inProgress = false) =>
        (inProgress ? "In progress · " : string.Empty) +
        $"{calendarEvent.Start.ToLocalTime():ddd} " +
        TimeFormatPolicy.FormatTime(
            calendarEvent.Start.ToLocalTime(),
            clockFormat) +
        "  " +
        (privacyMode ? "Meeting" : Truncate(calendarEvent.Subject));

    public static string Tooltip(
        CalendarEvent calendarEvent,
        bool privacyMode,
        bool revealed,
        string? clockFormat = null) =>
        privacyMode && !revealed
            ? Detailed(calendarEvent.Start, clockFormat)
            : $"{calendarEvent.Subject}\n" +
              Detailed(calendarEvent.Start, clockFormat);

    private static string Detailed(
        DateTimeOffset value,
        string? clockFormat)
    {
        var local = value.ToLocalTime();
        return $"{local:dddd, d MMMM} · " +
            TimeFormatPolicy.FormatTime(local, clockFormat);
    }

    private static string Truncate(string value) =>
        value.Length <= 60 ? value : value[..57] + "...";
}
