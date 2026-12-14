using FullScreenOutlookReminders.Core;
using Microsoft.Win32;

namespace FullScreenOutlookReminders.Services;

public sealed class WindowsStartupRegistration(string? processPath)
{
    private const string AppName = "FullScreenOutlookReminders";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsEnabled =>
        Registry.CurrentUser.OpenSubKey(RunKey)?.GetValue(AppName) is not null;

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (!enabled)
        {
            key.DeleteValue(AppName, false);
            return;
        }

        if (string.IsNullOrWhiteSpace(processPath))
            throw new InvalidOperationException("The startup command is unavailable for this process.");
        key.SetValue(AppName, StartupCommand.Build(processPath));
    }
}
