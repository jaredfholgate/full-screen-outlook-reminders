namespace FullScreenOutlookReminders.Core;

public static class PausePolicy
{
    public static IReadOnlyList<PauseChoice> Choices { get; } =
    [
        new("15 minutes", TimeSpan.FromMinutes(15)),
        new("30 minutes", TimeSpan.FromMinutes(30)),
        new("1 hour", TimeSpan.FromHours(1)),
        new("Until resumed", null),
    ];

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

public sealed record PauseChoice(string Label, TimeSpan? Duration);
