using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public static class WindowsUpdateInstaller
{
    public static void LaunchStaged(
        StagedUpdate staged,
        string targetExecutable,
        string targetNotice)
    {
        var processPath = Process.GetCurrentProcess().MainModule?.FileName;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !Path.GetFullPath(processPath).Equals(
                Path.GetFullPath(targetExecutable),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The update target changed before installation.");
        }
        var start = new ProcessStartInfo(staged.ExecutablePath)
        {
            UseShellExecute = false,
        };
        start.ArgumentList.Add("--apply-update");
        start.ArgumentList.Add($"--update-pid={Environment.ProcessId}");
        start.ArgumentList.Add($"--update-target={targetExecutable}");
        start.ArgumentList.Add($"--update-notice={targetNotice}");
        start.ArgumentList.Add($"--staged-notice={staged.NoticePath}");
        start.ArgumentList.Add($"--expected-exe={staged.ExecutableHash}");
        start.ArgumentList.Add($"--expected-notice={staged.NoticeHash}");
        if (Process.Start(start) is null)
            throw new IOException("The staged update could not be started.");
    }

    public static async Task<int> ApplyAsync(IReadOnlyList<string> args)
    {
        var targetExecutable = Required(args, "--update-target");
        var targetNotice = Required(args, "--update-notice");
        var stagedNotice = Required(args, "--staged-notice");
        var expectedExecutable = Required(args, "--expected-exe");
        var expectedNotice = Required(args, "--expected-notice");
        var processId = int.Parse(Required(args, "--update-pid"));
        var stagedExecutable = Environment.ProcessPath
            ?? throw new InvalidOperationException("The staged executable path is unavailable.");
        var localApplicationData =
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dataPath = Path.Combine(localApplicationData, "FullScreenOutlookReminders");
        var updateError = Path.Combine(dataPath, "update-error.txt");
        string? executableBackup = null;
        string? noticeBackup = null;
        Process? restarted = null;

        try
        {
            if (!UpdateInstallPolicy.IsExpectedInstallPath(targetExecutable, localApplicationData))
                throw new InvalidDataException("The requested update target is not the installed app path.");
            if (!IsHash(stagedExecutable, expectedExecutable) ||
                !IsHash(stagedNotice, expectedNotice))
            {
                throw new InvalidDataException("The staged update failed its final integrity check.");
            }
            await WaitForExitAsync(processId, TimeSpan.FromSeconds(45));
            var directory = Path.GetDirectoryName(targetExecutable)!;
            var replacement = Path.Combine(directory, $".replacement-{Guid.NewGuid():N}.exe");
            executableBackup = targetExecutable + ".previous";
            noticeBackup = targetNotice + ".previous";
            File.Copy(stagedExecutable, replacement, overwrite: true);
            File.Move(targetExecutable, executableBackup, overwrite: true);
            if (File.Exists(targetNotice))
                File.Move(targetNotice, noticeBackup, overwrite: true);
            File.Move(replacement, targetExecutable, overwrite: true);
            File.Copy(stagedNotice, targetNotice, overwrite: true);

            restarted = Process.Start(new ProcessStartInfo(targetExecutable)
            {
                UseShellExecute = true,
                Arguments = "--background",
            });
            if (restarted is null) throw new IOException("The updated application could not be started.");
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (restarted.HasExited)
                throw new IOException($"The updated application exited with code {restarted.ExitCode}.");
            File.Delete(executableBackup);
            if (File.Exists(noticeBackup)) File.Delete(noticeBackup);
            if (File.Exists(updateError)) File.Delete(updateError);
            return 0;
        }
        catch (Exception ex)
        {
            if (restarted is { HasExited: false })
            {
                restarted.Kill();
                restarted.WaitForExit();
            }
            RestoreBackup(targetExecutable, executableBackup);
            RestoreBackup(targetNotice, noticeBackup);
            Directory.CreateDirectory(dataPath);
            await File.WriteAllTextAsync(updateError, $"Update failed: {ex.Message}");
            if (File.Exists(targetExecutable))
                Process.Start(new ProcessStartInfo(targetExecutable)
                {
                    UseShellExecute = true,
                    Arguments = "--background",
                });
            return 1;
        }
    }

    private static async Task WaitForExitAsync(int processId, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                if (process.HasExited) return;
            }
            catch (ArgumentException)
            {
                return;
            }
            await Task.Delay(100);
        }
        throw new TimeoutException("The current application did not exit in time for the update.");
    }

    private static string Required(IReadOnlyList<string> args, string name)
    {
        var prefix = name + "=";
        var value = args.FirstOrDefault(
            arg => arg.StartsWith(prefix, StringComparison.Ordinal));
        return value is null
            ? throw new ArgumentException($"Missing update argument {name}.")
            : value[prefix.Length..];
    }

    private static bool IsHash(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static void RestoreBackup(string target, string? backup)
    {
        if (backup is null || !File.Exists(backup)) return;
        if (File.Exists(target)) File.Delete(target);
        File.Move(backup, target);
    }
}
