namespace FullScreenOutlookReminders.Core;

public static class PausePolicy
{
    public static bool IsPaused(AppSettings settings, DateTimeOffset now) =>
        settings.PauseIndefinitely ||
        settings.PauseUntil is { } until && until > now;

    public static string? Status(AppSettings settings, DateTimeOffset now) =>
        settings.PauseIndefinitely
            ? "Reminders are paused until resumed"
            : settings.PauseUntil is { } until && until > now
                ? $"Reminders paused until {until.ToLocalTime():h:mm tt}"
                : null;
}
