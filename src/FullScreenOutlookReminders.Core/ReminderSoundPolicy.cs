namespace FullScreenOutlookReminders.Core;

public static class ReminderSoundPolicy
{
    public static string[] Choices { get; } =
        ["Exclamation", "Asterisk", "Beep", "Hand", "Question"];

    public static string Normalize(string? value) =>
        Choices.FirstOrDefault(
            choice => choice.Equals(value, StringComparison.OrdinalIgnoreCase)) ??
        "Exclamation";

    public static bool ShouldPlay(bool enabled, bool isManualPreview) =>
        enabled && !isManualPreview;
}
