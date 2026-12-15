namespace FullScreenOutlookReminders.Core;

public static class ProcessRecoveryPolicy
{
    public const int UnexpectedFailure = 100;
    public const int UserRequested = 101;
    public const int UpdateRestart = 102;
    public const int SingleInstance = 103;
    public const int StartupFailed = 104;
    public const int SessionEnding = 105;
    public const int SupervisorComplete = 106;
    public const int MaximumRestartAttempts = 3;
    public static readonly TimeSpan StableRun = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RetryWindow = TimeSpan.FromMinutes(10);

    public static int ExitCode(DiagnosticExitReason reason, int fallback = 0) =>
        reason switch
        {
            DiagnosticExitReason.UnexpectedFailure => UnexpectedFailure,
            DiagnosticExitReason.StartupFailed => StartupFailed,
            DiagnosticExitReason.UserRequested => UserRequested,
            DiagnosticExitReason.UpdateRestart or
                DiagnosticExitReason.UpdateApplySucceeded or
                DiagnosticExitReason.UpdateApplyFailed => UpdateRestart,
            DiagnosticExitReason.SingleInstance => SingleInstance,
            DiagnosticExitReason.SessionEnding => SessionEnding,
            _ => fallback,
        };

    public static bool ShouldRestart(
        int exitCode,
        TimeSpan runDuration,
        int restartAttempts,
        DateTimeOffset now,
        DateTimeOffset? firstFailure,
        out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        if (exitCode is
            UserRequested or
            UpdateRestart or
            SingleInstance or
            StartupFailed or
            SessionEnding or
            SupervisorComplete)
        {
            return false;
        }
        var failures = runDuration >= StableRun
            ? 1
            : restartAttempts + 1;
        if (firstFailure is not null &&
            runDuration < StableRun &&
            now - firstFailure.Value > RetryWindow)
        {
            failures = 1;
        }
        if (failures > MaximumRestartAttempts) return false;
        delay = TimeSpan.FromSeconds(Math.Pow(
            2,
            Math.Max(0, failures - 1) * 1.0) * 2);
        return true;
    }
}
