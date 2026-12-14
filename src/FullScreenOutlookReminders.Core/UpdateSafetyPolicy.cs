namespace FullScreenOutlookReminders.Core;

public static class UpdateSafetyPolicy
{
    public static bool CanAutoInstall(
        bool hasActiveReminder,
        bool isSignInWindowVisible,
        bool hasCalendarData,
        bool hasImminentReminder) =>
        hasCalendarData &&
        !hasActiveReminder &&
        !isSignInWindowVisible &&
        !hasImminentReminder;

    public static bool IsReminderImminent(
        DateTimeOffset wakeAt,
        DateTimeOffset endsAt,
        DateTimeOffset now,
        TimeSpan buffer) =>
        endsAt > now &&
        wakeAt <= now + buffer;
}
