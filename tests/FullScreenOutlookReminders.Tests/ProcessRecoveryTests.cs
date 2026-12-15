using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders.Tests;

public sealed class ProcessRecoveryTests
{
    [Theory]
    [InlineData(ProcessRecoveryPolicy.UserRequested)]
    [InlineData(ProcessRecoveryPolicy.UpdateRestart)]
    [InlineData(ProcessRecoveryPolicy.SingleInstance)]
    [InlineData(ProcessRecoveryPolicy.StartupFailed)]
    [InlineData(ProcessRecoveryPolicy.SessionEnding)]
    [InlineData(ProcessRecoveryPolicy.SupervisorComplete)]
    public void RecoveryPolicy_DoesNotRestartIntentionalOrPermanentExit(
        int exitCode)
    {
        Assert.False(ProcessRecoveryPolicy.ShouldRestart(
            exitCode,
            TimeSpan.FromSeconds(1),
            0,
            DateTimeOffset.UtcNow,
            null,
            out _));
    }

    [Fact]
    public void RecoveryPolicy_BoundsFastFailureBackoff()
    {
        var now = DateTimeOffset.UtcNow;
        var delays = new List<TimeSpan>();

        for (var attempts = 0; attempts < ProcessRecoveryPolicy.MaximumRestartAttempts; attempts++)
        {
            Assert.True(ProcessRecoveryPolicy.ShouldRestart(
                ProcessRecoveryPolicy.UnexpectedFailure,
                TimeSpan.FromSeconds(1),
                attempts,
                now,
                now,
                out var delay));
            delays.Add(delay);
        }
        Assert.Equal(
            [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)],
            delays);
        Assert.False(ProcessRecoveryPolicy.ShouldRestart(
            ProcessRecoveryPolicy.UnexpectedFailure,
            TimeSpan.FromSeconds(1),
            ProcessRecoveryPolicy.MaximumRestartAttempts,
            now,
            now,
            out _));
    }

    [Fact]
    public void RecoveryPolicy_ResetsAfterStableRun()
    {
        Assert.True(ProcessRecoveryPolicy.ShouldRestart(
            1,
            ProcessRecoveryPolicy.StableRun,
            ProcessRecoveryPolicy.MaximumRestartAttempts,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(-1),
            out var delay));

        Assert.Equal(TimeSpan.FromSeconds(2), delay);
    }

    [Fact]
    public async Task Supervisor_RestartsUnexpectedExitThenHonorsIntentionalExit()
    {
        var exits = new Queue<int>([
            ProcessRecoveryPolicy.UnexpectedFailure,
            ProcessRecoveryPolicy.UserRequested,
        ]);
        var directory = NewDirectory();
        var delays = new List<TimeSpan>();
        var supervisor = new SupervisorService(
            "unused",
            new DiagnosticLog(Path.Combine(directory, "diagnostics.log")),
            () => DateTimeOffset.UtcNow,
            (delay, _) =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            },
            _ => Task.FromResult(exits.Dequeue()));
        try
        {
            var exit = await supervisor.RunAsync(CancellationToken.None);

            Assert.Equal(ProcessRecoveryPolicy.UserRequested, exit);
            Assert.Empty(exits);
            Assert.Equal([TimeSpan.FromSeconds(2)], delays);
            var diagnostics = File.ReadAllText(
                Path.Combine(directory, "diagnostics.log"));
            Assert.Contains(
                "event=supervisor child-exited code=100 run_ms=",
                diagnostics);
            Assert.Contains(
                "event=supervisor restart-stopped code=101 attempts=1",
                diagnostics);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Supervisor_StopsAfterRecoveryBudgetIsExhausted()
    {
        var childRuns = 0;
        var directory = NewDirectory();
        var supervisor = new SupervisorService(
            "unused",
            new DiagnosticLog(Path.Combine(directory, "diagnostics.log")),
            () => DateTimeOffset.UtcNow,
            (_, _) => Task.CompletedTask,
            _ =>
            {
                childRuns++;
                return Task.FromResult(
                    ProcessRecoveryPolicy.UnexpectedFailure);
            });
        try
        {
            var exit = await supervisor.RunAsync(CancellationToken.None);

            Assert.Equal(
                ProcessRecoveryPolicy.UnexpectedFailure,
                exit);
            Assert.Equal(
                ProcessRecoveryPolicy.MaximumRestartAttempts + 1,
                childRuns);
            Assert.Contains(
                "event=supervisor restart-stopped code=100 attempts=3",
                File.ReadAllText(
                    Path.Combine(directory, "diagnostics.log")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string NewDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "into-focus-recovery-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
