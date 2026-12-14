namespace FullScreenOutlookReminders.Core;

public static class SnoozePolicy
{
    public static DateTimeOffset? GetNextWake(
        DateTimeOffset meetingStart,
        DateTimeOffset now,
        int intervalSeconds = 60)
    {
        var remaining = meetingStart - now;
        if (remaining <= TimeSpan.FromMinutes(1)) return null;

        intervalSeconds = Math.Max(1, intervalSeconds);
        var interval = TimeSpan.FromSeconds(intervalSeconds);
        var multiples = Math.Floor(remaining / interval);
        var wakeRemaining = TimeSpan.FromSeconds(multiples * intervalSeconds);
        if (wakeRemaining >= remaining) wakeRemaining -= interval;
        if (wakeRemaining < TimeSpan.FromMinutes(1))
            wakeRemaining = TimeSpan.FromMinutes(1);
        return meetingStart - wakeRemaining;
    }
}
