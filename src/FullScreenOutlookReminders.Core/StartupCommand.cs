namespace FullScreenOutlookReminders.Core;

public static class StartupCommand
{
    public static string Build(string processPath) =>
        $"\"{processPath.Replace("\"", "\"\"", StringComparison.Ordinal)}\" --background";
}
