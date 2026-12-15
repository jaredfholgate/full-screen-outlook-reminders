namespace FullScreenOutlookReminders.Core;

public sealed record SystemSoundResolution(
    string? FilePath,
    string? UnavailableReason)
{
    public bool IsAvailable => FilePath is not null;
}

public static class SystemSoundPolicy
{
    public static SystemSoundResolution Resolve(
        string? choice,
        string? registeredPath,
        Func<string, bool> fileExists)
    {
        var displayName = ReminderSoundPolicy.DisplayName(choice);
        var path = Environment.ExpandEnvironmentVariables(
            registeredPath?.Trim().Trim('"') ?? string.Empty);
        if (path.Length == 0)
        {
            return new(
                null,
                $"{displayName} is not configured in the current Windows sound scheme.");
        }
        if (!Path.GetExtension(path).Equals(
                ".wav",
                StringComparison.OrdinalIgnoreCase) ||
            !fileExists(path))
        {
            return new(
                null,
                $"{displayName} is unavailable. Choose another sound or restore it in Windows Settings.");
        }
        return new(path, null);
    }
}
