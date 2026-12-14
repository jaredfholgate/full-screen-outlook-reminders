namespace FullScreenOutlookReminders.Core;

public sealed record AppSettings
{
    public int LeadMinutes { get; init; } = 1;
    public bool StartWithWindows { get; init; } = true;
    public bool AutomaticUpdateChecks { get; init; }
    public bool ShowOnAllScreens { get; init; } = true;
    public bool IgnoreEventsWithoutMeetingLink { get; init; }

    public static AppSettings Normalize(AppSettings? settings) => new()
    {
        LeadMinutes = Math.Clamp(settings?.LeadMinutes ?? 1, 0, 60),
        StartWithWindows = settings?.StartWithWindows ?? true,
        AutomaticUpdateChecks = settings?.AutomaticUpdateChecks ?? false,
        ShowOnAllScreens = settings?.ShowOnAllScreens ?? true,
        IgnoreEventsWithoutMeetingLink = settings?.IgnoreEventsWithoutMeetingLink ?? false,
    };

    public static bool LeadTimeChanged(AppSettings current, AppSettings updated) =>
        current.LeadMinutes != Normalize(updated).LeadMinutes;
}
