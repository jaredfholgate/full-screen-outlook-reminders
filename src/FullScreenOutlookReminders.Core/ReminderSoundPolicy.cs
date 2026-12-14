namespace FullScreenOutlookReminders.Core;

public static class ReminderSoundPolicy
{
    public static string[] Choices { get; } =
        ["BrightChime", "TwoNoteChime", "SoftPulse", "Custom"];

    public static string Normalize(string? value) =>
        value?.ToUpperInvariant() switch
        {
            "TWONOTECHIME" or "ASTERISK" => "TwoNoteChime",
            "SOFTPULSE" or "BEEP" => "SoftPulse",
            "CUSTOM" => "Custom",
            "HAND" or "QUESTION" or "EXCLAMATION" or "BRIGHTCHIME" => "BrightChime",
            _ => "BrightChime",
        };

    public static string DisplayName(string? value) =>
        Normalize(value) switch
        {
            "TwoNoteChime" => "Two-note chime",
            "SoftPulse" => "Soft pulse",
            "Custom" => "Custom WAV file",
            _ => "Bright chime (default)",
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
}
