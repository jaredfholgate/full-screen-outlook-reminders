namespace FullScreenOutlookReminders.Core;

public static class OutlookCategoryPolicy
{
    public static string? ResolveColor(
        IEnumerable<string>? eventCategories,
        IReadOnlyDictionary<string, string>? masterCategories)
    {
        if (eventCategories is null || masterCategories is null)
        {
            return null;
        }
        foreach (var category in eventCategories)
        {
            if (TryGetPreset(masterCategories, category, out var preset) &&
                PresetColor(preset) is { } color)
            {
                return color;
            }
        }
        return null;
    }

    private static bool TryGetPreset(
        IReadOnlyDictionary<string, string> masterCategories,
        string category,
        out string preset)
    {
        if (masterCategories.TryGetValue(category, out preset!))
        {
            return true;
        }
        preset = masterCategories
            .FirstOrDefault(pair =>
                pair.Key.Equals(category, StringComparison.OrdinalIgnoreCase))
            .Value;
        return preset is not null;
    }

    public static string? PresetColor(string? preset) =>
        preset?.ToUpperInvariant() switch
        {
            "PRESET0" => "#E74856",
            "PRESET1" => "#F7630C",
            "PRESET2" => "#8E562E",
            "PRESET3" => "#FFB900",
            "PRESET4" => "#13A10E",
            "PRESET5" => "#00B7C3",
            "PRESET6" => "#6B7D16",
            "PRESET7" => "#0078D7",
            "PRESET8" => "#8764B8",
            "PRESET9" => "#C239B3",
            "PRESET10" => "#69797E",
            "PRESET11" => "#4A5459",
            "PRESET12" => "#7A7574",
            "PRESET13" => "#5D5A58",
            "PRESET14" => "#323130",
            "PRESET15" => "#A4262C",
            "PRESET16" => "#CA5010",
            "PRESET17" => "#6E4B32",
            "PRESET18" => "#986F0B",
            "PRESET19" => "#107C10",
            "PRESET20" => "#038387",
            "PRESET21" => "#4B6223",
            "PRESET22" => "#005A9E",
            "PRESET23" => "#5C2D91",
            "PRESET24" => "#750B1C",
            _ => null,
        };
}
