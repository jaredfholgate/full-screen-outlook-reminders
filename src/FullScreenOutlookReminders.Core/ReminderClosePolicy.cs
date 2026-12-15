namespace FullScreenOutlookReminders.Core;

public static class ReminderClosePolicy
{
    public static bool ShouldMarkShown(bool isManualPreview) =>
        !isManualPreview;

    public static string ActionLabel(bool isManualPreview) =>
        isManualPreview ? "Close" : "Dismiss";

    public static string EscapeHint(bool isManualPreview) =>
        isManualPreview ? "Press Esc to close" : "Press Esc to dismiss";
}
