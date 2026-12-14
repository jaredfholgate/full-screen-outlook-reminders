using System.ComponentModel;
using System.Diagnostics;

namespace FullScreenOutlookReminders.Core;

public static class ExternalLinkLauncher
{
    public static bool TryOpen(
        string url,
        string linkName,
        Action<string> reportFailure,
        Func<ProcessStartInfo, Process?>? start = null)
    {
        try
        {
            var launch = start ?? (info => Process.Start(info));
            using var process = launch(new ProcessStartInfo(url)
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex) when (
            ex is Win32Exception or InvalidOperationException or ObjectDisposedException)
        {
            reportFailure(
                $"The {linkName} could not be opened.\n\n{ex.Message}");
            return false;
        }
    }
}
