namespace FullScreenOutlookReminders.Core;

public static class SnoozePolicy
{
    public static DateTimeOffset? GetNextWake(
        DateTimeOffset meetingStart,
        DateTimeOffset now)
    {
        var remaining = meetingStart - now;
        if (remaining <= TimeSpan.FromMinutes(1)) return null;

        var wholeMinutes = Math.Floor(remaining.TotalMinutes);
        var wakeAt = meetingStart.AddMinutes(-wholeMinutes);
        return wakeAt > now ? wakeAt : wakeAt.AddMinutes(1);
    }
}
