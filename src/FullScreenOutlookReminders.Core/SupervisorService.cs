using System.Diagnostics;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class SupervisorService
{
    private readonly string executablePath;
    private readonly DiagnosticLog diagnostics;
    private readonly Func<DateTimeOffset> utcNow;
    private readonly Func<TimeSpan, CancellationToken, Task> delayAsync;
    private readonly Func<CancellationToken, Task<int>> runChildAsync;

    public SupervisorService(
        string executablePath,
        DiagnosticLog diagnostics,
        Func<DateTimeOffset>? utcNow = null,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
        Func<CancellationToken, Task<int>>? runChildAsync = null)
    {
        this.executablePath = executablePath;
        this.diagnostics = diagnostics;
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        this.delayAsync = delayAsync ?? Task.Delay;
        this.runChildAsync = runChildAsync ?? RunChildAsync;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var restartAttempts = 0;
        DateTimeOffset? firstFailure = null;
        diagnostics.WriteSupervisor("started");
        while (!cancellationToken.IsCancellationRequested)
        {
            var startedAt = utcNow();
            var exitCode = await this.runChildAsync(cancellationToken);
            var now = utcNow();
            diagnostics.WriteSupervisor(
                $"child-exited code={exitCode} run_ms={(long)(now - startedAt).TotalMilliseconds}");
            if (!ProcessRecoveryPolicy.ShouldRestart(
                    exitCode,
                    now - startedAt,
                    restartAttempts,
                    now,
                    firstFailure,
                    out var delay))
            {
                diagnostics.WriteSupervisor(
                    $"restart-stopped code={exitCode} attempts={restartAttempts}");
                return exitCode;
            }
            if (now - startedAt >= ProcessRecoveryPolicy.StableRun ||
                firstFailure is { } initialFailure &&
                now - initialFailure > ProcessRecoveryPolicy.RetryWindow)
            {
                restartAttempts = 0;
                firstFailure = now;
            }
            else
            {
                firstFailure ??= now;
            }
            restartAttempts++;
            diagnostics.WriteSupervisor(
                $"restart-scheduled attempt={restartAttempts} delay_ms={(int)delay.TotalMilliseconds}");
            await delayAsync(delay, cancellationToken);
        }
        return ProcessRecoveryPolicy.SupervisorComplete;
    }

    private async Task<int> RunChildAsync(
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executablePath)
        {
            UseShellExecute = false,
            Arguments = "--background --supervisor-child",
        };
        start.Environment["INTOFOCUS_SUPERVISOR_PID"] =
            Environment.ProcessId.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        var child = Process.Start(start) ?? throw new InvalidOperationException(
            "The supervised Into Focus process could not be started.");
        diagnostics.WriteSupervisor(
            $"child-started pid={child.Id}");
        try
        {
            await child.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (!child.HasExited) child.Kill(entireProcessTree: false);
            await child.WaitForExitAsync();
            return ProcessRecoveryPolicy.SupervisorComplete;
        }
        return child.ExitCode;
    }
}
