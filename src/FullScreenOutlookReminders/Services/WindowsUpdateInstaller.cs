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
        string targetNotice,
        string? targetReadme = null)
    {
        var processPath = Process.GetCurrentProcess().MainModule?.FileName;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !Path.GetFullPath(processPath).Equals(
                Path.GetFullPath(targetExecutable),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The update target changed before installation.");
        }
        using var launcher = UpdateLaunchFile.Create(
            staged.ExecutablePath,
            Path.GetDirectoryName(targetExecutable)!,
            staged.ExecutableHash);
        var start = new ProcessStartInfo(launcher.Path)
        {
            UseShellExecute = false,
        };
        start.ArgumentList.Add("--apply-update");
        start.ArgumentList.Add($"--update-pid={Environment.ProcessId}");
        if (Environment.GetEnvironmentVariable(
                "INTOFOCUS_SUPERVISOR_PID") is { } supervisorPid)
        {
            start.ArgumentList.Add(
                $"--update-supervisor-pid={supervisorPid}");
        }
        start.ArgumentList.Add($"--update-target={targetExecutable}");
        start.ArgumentList.Add($"--update-notice={targetNotice}");
        start.ArgumentList.Add($"--staged-notice={staged.NoticePath}");
        start.ArgumentList.Add($"--expected-exe={staged.ExecutableHash}");
        start.ArgumentList.Add($"--expected-notice={staged.NoticeHash}");
        if (targetReadme is not null &&
            staged.ReadmePath is not null &&
            staged.ReadmeHash is not null)
        {
            start.ArgumentList.Add($"--update-readme={targetReadme}");
            start.ArgumentList.Add($"--staged-readme={staged.ReadmePath}");
            start.ArgumentList.Add($"--expected-readme={staged.ReadmeHash}");
        }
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
        var targetReadme = Optional(args, "--update-readme");
        var stagedReadme = Optional(args, "--staged-readme");
        var expectedReadme = Optional(args, "--expected-readme");
        if (new[] { targetReadme, stagedReadme, expectedReadme }.Count(value => value is not null)
            is not 0 and not 3)
        {
            throw new ArgumentException("The update README arguments are incomplete.");
        }
        var processId = int.Parse(Required(args, "--update-pid"));
        var supervisorPid = Optional(args, "--update-supervisor-pid") is { } supervisor
            ? int.Parse(supervisor)
            : (int?)null;
        var stagedExecutable = Environment.ProcessPath
            ?? throw new InvalidOperationException("The staged executable path is unavailable.");
        var localApplicationData =
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dataPath = AppPaths.PrepareDataDirectory(
            targetExecutable,
            localApplicationData);
        var updateError = Path.Combine(dataPath, "update-error.txt");
        string? executableBackup = null;
        string? noticeBackup = null;
        string? readmeBackup = null;
        string? replacement = null;
        var hadNotice = false;
        var hadReadme = false;
        Process? restarted = null;

        try
        {
            if (!UpdateInstallPolicy.IsExpectedInstallPath(targetExecutable, localApplicationData))
                throw new InvalidDataException("The requested update target is not the installed app path.");
            if (!IsHash(stagedExecutable, expectedExecutable) ||
                !IsHash(stagedNotice, expectedNotice) ||
                stagedReadme is not null &&
                expectedReadme is not null &&
                !IsHash(stagedReadme, expectedReadme))
            {
                throw new InvalidDataException("The staged update failed its final integrity check.");
            }
            await WaitForExitAsync(processId, TimeSpan.FromSeconds(45));
            if (supervisorPid is { } pendingSupervisor)
            {
                await WaitForExitAsync(
                    pendingSupervisor,
                    TimeSpan.FromSeconds(45));
            }
            var directory = Path.GetDirectoryName(targetExecutable)!;
            replacement = Path.Combine(directory, $".replacement-{Guid.NewGuid():N}.exe");
            executableBackup = targetExecutable + ".previous";
            noticeBackup = targetNotice + ".previous";
            readmeBackup = targetReadme is null ? null : targetReadme + ".previous";
            hadNotice = File.Exists(targetNotice);
            hadReadme = targetReadme is not null && File.Exists(targetReadme);
            File.Copy(stagedExecutable, replacement, overwrite: true);
            File.Move(targetExecutable, executableBackup, overwrite: true);
            if (hadNotice)
                File.Move(targetNotice, noticeBackup, overwrite: true);
            if (hadReadme)
                File.Move(targetReadme!, readmeBackup!, overwrite: true);
            File.Move(replacement, targetExecutable, overwrite: true);
            File.Copy(stagedNotice, targetNotice, overwrite: true);
            if (targetReadme is not null &&
                stagedReadme is not null)
            {
                File.Copy(stagedReadme, targetReadme, overwrite: true);
            }

            restarted = Process.Start(new ProcessStartInfo(targetExecutable)
            {
                UseShellExecute = true,
                Arguments = "--supervisor",
            });
            if (restarted is null) throw new IOException("The updated application could not be started.");
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (restarted.HasExited)
                throw new IOException($"The updated application exited with code {restarted.ExitCode}.");
            File.Delete(executableBackup);
            if (File.Exists(noticeBackup)) File.Delete(noticeBackup);
            if (readmeBackup is not null && File.Exists(readmeBackup))
                File.Delete(readmeBackup);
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
            RestoreBackup(targetExecutable, executableBackup, hadTarget: true);
            RestoreBackup(targetNotice, noticeBackup, hadNotice);
            RestoreBackup(targetReadme, readmeBackup, hadReadme);
            if (replacement is not null && File.Exists(replacement))
                File.Delete(replacement);
            Directory.CreateDirectory(dataPath);
            await File.WriteAllTextAsync(updateError, $"Update failed: {ex.Message}");
            if (File.Exists(targetExecutable))
                Process.Start(new ProcessStartInfo(targetExecutable)
                {
                    UseShellExecute = true,
                    Arguments = "--supervisor",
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

    private static string? Optional(IReadOnlyList<string> args, string name)
    {
        var prefix = name + "=";
        return args.FirstOrDefault(
            arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    private static bool IsHash(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        return actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static void RestoreBackup(
        string? target,
        string? backup,
        bool hadTarget)
    {
        if (target is null) return;
        if (backup is not null && File.Exists(backup))
        {
            if (File.Exists(target)) File.Delete(target);
            File.Move(backup, target);
        }
        else if (!hadTarget && File.Exists(target))
        {
            File.Delete(target);
        }
    }
}
