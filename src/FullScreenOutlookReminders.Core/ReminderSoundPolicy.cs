namespace FullScreenOutlookReminders.Core;

public static class ReminderSoundPolicy
{
    public const string Default = "WindowsCalendarReminder";

    public static string[] Choices { get; } =
        [
            "BrightChime",
            "TwoNoteChime",
            "SoftPulse",
            "WindowsCalendarReminder",
            "WindowsNewEmail",
            "Custom",
        ];

    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Default
            : value.ToUpperInvariant() switch
            {
                "TWONOTECHIME" or "ASTERISK" => "TwoNoteChime",
                "SOFTPULSE" or "BEEP" => "SoftPulse",
                "WINDOWSCALENDARREMINDER" => "WindowsCalendarReminder",
                "WINDOWSNEWEMAIL" => "WindowsNewEmail",
                "CUSTOM" => "Custom",
                "HAND" or "QUESTION" or "EXCLAMATION" or "BRIGHTCHIME" => "BrightChime",
                _ => "BrightChime",
            };

    public static string DisplayName(string? value) =>
        Normalize(value) switch
        {
            "TwoNoteChime" => "Two-note chime",
            "SoftPulse" => "Soft pulse",
            "WindowsCalendarReminder" => "Windows calendar reminder",
            "WindowsNewEmail" => "Windows new email notification",
            "Custom" => "Custom WAV file",
            _ => "Bright chime",
        };

    public static string? BundledAsset(string? value) =>
        Normalize(value) switch
        {
            "BrightChime" => "BrightChime.wav",
            "TwoNoteChime" => "TwoNoteChime.wav",
            "SoftPulse" => "SoftPulse.wav",
            _ => null,
        };

    public static bool ShouldPlay(bool enabled, bool isManualPreview) =>
        enabled && !isManualPreview;

    public static string? WindowsEventName(string? value) =>
        Normalize(value) switch
        {
            "WindowsCalendarReminder" => "Notification.Reminder",
            "WindowsNewEmail" => "Notification.Mail",
            _ => null,
        };
}
