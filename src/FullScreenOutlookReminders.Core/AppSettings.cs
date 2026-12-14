namespace FullScreenOutlookReminders.Core;

public sealed record AppSettings
{
    public int LeadMinutes { get; init; } = 1;
    public bool StartWithWindows { get; init; } = true;

    public static AppSettings Normalize(AppSettings? settings) => new()
    {
        LeadMinutes = Math.Clamp(settings?.LeadMinutes ?? 1, 0, 60),
        StartWithWindows = settings?.StartWithWindows ?? true,
    };
}
