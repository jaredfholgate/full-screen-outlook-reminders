namespace FullScreenOutlookReminders.Core;

public static class UpdateInstallPolicy
{
    public static bool IsExpectedInstallPath(string processPath, string localApplicationData) =>
        PathsEqual(
            Path.GetFullPath(processPath),
            Path.Combine(
                localApplicationData,
                "Programs",
                "IntoFocus",
                "IntoFocus.exe"));

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);
}
