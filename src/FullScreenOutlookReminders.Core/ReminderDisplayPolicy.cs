namespace FullScreenOutlookReminders.Core;

public sealed record DisplayBounds(string DeviceName, int Left, int Top, int Width, int Height, bool IsPrimary);

public static class ReminderDisplayPolicy
{
    public static IReadOnlyList<DisplayBounds> Select(
        IEnumerable<DisplayBounds> displays,
        bool showOnAllScreens)
    {
        var available = displays
            .DistinctBy(display => display.DeviceName, StringComparer.Ordinal)
            .ToArray();
        if (showOnAllScreens) return available;
        return available.Where(display => display.IsPrimary).Take(1).ToArray();
    }
}
