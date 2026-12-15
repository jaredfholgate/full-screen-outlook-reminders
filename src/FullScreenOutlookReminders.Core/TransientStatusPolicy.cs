namespace FullScreenOutlookReminders.Core;

public static class TransientStatusPolicy
{
    public static readonly TimeSpan ClearAfter = TimeSpan.FromSeconds(4);

    public static bool ShouldClear(
        bool success,
        int messageRevision,
        int currentRevision) =>
        success && messageRevision == currentRevision;
}
