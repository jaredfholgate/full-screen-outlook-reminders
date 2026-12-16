using System.Text.Json.Serialization;

namespace FullScreenOutlookReminders.Core;

public sealed record AppSettings
{
    public int LeadMinutes { get; init; } = 1;
    public int? LeadSeconds { get; init; }
    public bool LeadTimeInSeconds { get; init; }
    public int SnoozeSeconds { get; init; } = 60;
    public bool SnoozeTimeInSeconds { get; init; }
    public bool StartWithWindows { get; init; } = true;
    public bool AutomaticUpdateChecks { get; init; }
    public bool AutomaticUpgrades { get; init; }
    public bool ShowOnAllScreens { get; init; } = true;
    public bool PlayReminderSound { get; init; } = true;
    public string ReminderSound { get; init; } = ReminderSoundPolicy.Default;
    public string? CustomReminderSoundName { get; init; }
    public bool PrivacyMode { get; init; }
    public DateTimeOffset? PauseUntil { get; init; }
    public bool PauseIndefinitely { get; init; }
    public bool IgnoreEventsWithoutMeetingLink { get; init; }
    public int CalendarLookAheadHours { get; init; } = 48;
    public int UpcomingMeetingCount { get; init; } = 10;
    public string TrayClickAction { get; init; } = TrayClickPolicy.NextMeeting;
    public string Theme { get; init; } = "System";
    public string ClockFormat { get; init; } = TimeFormatPolicy.TwentyFourHour;
    public string[]? IncludedResponseStatuses { get; init; }
    public string[]? ExcludedSubjectKeywords { get; init; }
    public string[]? SelectedCalendarIds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowAllMeetings { get; init; }

    public static AppSettings Normalize(AppSettings? settings)
    {
        var leadSeconds = Math.Clamp(
            settings?.LeadSeconds ?? (settings?.LeadMinutes ?? 1) * 60,
            0,
            3600);
        return new AppSettings
        {
            LeadMinutes = leadSeconds / 60,
            LeadSeconds = leadSeconds,
            LeadTimeInSeconds = settings?.LeadTimeInSeconds ?? false,
            SnoozeSeconds = Math.Clamp(
                settings?.SnoozeSeconds <= 0 ? 60 : settings?.SnoozeSeconds ?? 60,
                1,
                3600),
            SnoozeTimeInSeconds = settings?.SnoozeTimeInSeconds ?? false,
            StartWithWindows = settings?.StartWithWindows ?? true,
            AutomaticUpdateChecks =
                settings?.AutomaticUpgrades == true ||
                settings?.AutomaticUpdateChecks == true,
            AutomaticUpgrades = settings?.AutomaticUpgrades ?? false,
            ShowOnAllScreens = settings?.ShowOnAllScreens ?? true,
            PlayReminderSound = settings?.PlayReminderSound ?? true,
            ReminderSound = ReminderSoundPolicy.Normalize(settings?.ReminderSound),
            CustomReminderSoundName = NormalizeFileName(settings?.CustomReminderSoundName),
            PrivacyMode = settings?.PrivacyMode ?? false,
            PauseUntil = settings?.PauseIndefinitely == true
                ? null
                : settings?.PauseUntil,
            PauseIndefinitely = settings?.PauseIndefinitely ?? false,
            IgnoreEventsWithoutMeetingLink = settings?.IgnoreEventsWithoutMeetingLink ?? false,
            CalendarLookAheadHours = Math.Clamp(
                settings?.CalendarLookAheadHours <= 0 ? 48 : settings?.CalendarLookAheadHours ?? 48,
                1,
                168),
            UpcomingMeetingCount = Math.Clamp(
                settings?.UpcomingMeetingCount <= 0 ? 10 : settings?.UpcomingMeetingCount ?? 10,
                1,
                50),
            TrayClickAction = TrayClickPolicy.Normalize(settings?.TrayClickAction),
            Theme = ThemePolicy.Normalize(settings?.Theme),
            ClockFormat = TimeFormatPolicy.Normalize(settings?.ClockFormat),
            IncludedResponseStatuses = ResponseStatusPolicy.Normalize(
                settings?.IncludedResponseStatuses,
                settings?.ShowAllMeetings == true),
            ExcludedSubjectKeywords = SubjectExclusionPolicy.Normalize(
                settings?.ExcludedSubjectKeywords),
            ShowAllMeetings = null,
            SelectedCalendarIds = settings?.SelectedCalendarIds?
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .ToArray() ?? [],
        };
    }

    public static bool LeadTimeChanged(AppSettings current, AppSettings updated) =>
        EffectiveLeadSeconds(current) != EffectiveLeadSeconds(updated);

    public static int EffectiveLeadSeconds(AppSettings? settings) =>
        Normalize(settings).LeadSeconds!.Value;

    public static int EffectiveSnoozeSeconds(AppSettings? settings) =>
        Normalize(settings).SnoozeSeconds;

    public static DateTimeOffset CalendarLookAheadEnd(
        DateTimeOffset now,
        AppSettings? settings) =>
        now.AddHours(Normalize(settings).CalendarLookAheadHours);

    private static string? NormalizeFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var name = Path.GetFileName(value.Trim());
        return name.Length > 180 ? name[..180] : name;
    }
}
