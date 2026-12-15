using FullScreenOutlookReminders.Core;
using Microsoft.Win32;

namespace FullScreenOutlookReminders.Services;

public sealed class WindowsStartupRegistration(string? processPath)
{
    private const string LegacyAppName = "FullScreenOutlookReminders";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsEnabled =>
        Registry.CurrentUser.OpenSubKey(RunKey)?
            .GetValue(AppPaths.StartupValueName) is not null;

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue(LegacyAppName, false);
        if (!enabled)
        {
            key.DeleteValue(AppPaths.StartupValueName, false);
            return;
        }

        if (string.IsNullOrWhiteSpace(processPath))
            throw new InvalidOperationException("The startup command is unavailable for this process.");
        key.SetValue(
            AppPaths.StartupValueName,
            StartupCommand.Build(processPath));
    }
}
