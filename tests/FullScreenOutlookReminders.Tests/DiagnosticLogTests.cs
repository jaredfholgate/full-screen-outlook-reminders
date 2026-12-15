using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class DiagnosticLogTests
{
    [Fact]
    public void WriteException_NeverWritesExceptionMessages()
    {
        var directory = NewDirectory();
        try
        {
            var path = Path.Combine(directory, "diagnostics.log");
            var log = new DiagnosticLog(path);
            var exception = new InvalidOperationException(
                "secret meeting and access_token=abc123",
                new IOException("private@example.test"));

            Assert.True(log.WriteException(
                DiagnosticExceptionSource.Dispatcher,
                exception));

            var content = File.ReadAllText(path);
            Assert.Contains("InvalidOperationException", content);
            Assert.Contains("IOException", content);
            Assert.DoesNotContain("secret meeting", content);
            Assert.DoesNotContain("access_token", content);
            Assert.DoesNotContain("private@example.test", content);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Write_RotatesBeforeExceedingTheConfiguredLimit()
    {
        var directory = NewDirectory();
        try
        {
            var path = Path.Combine(directory, "diagnostics.log");
            var log = new DiagnosticLog(path, maximumFileBytes: 512);

            for (var index = 0; index < 30; index++)
            {
                Assert.True(log.WriteExit(
                    DiagnosticExitReason.UserRequested,
                    index));
            }

            Assert.True(File.Exists(path));
            Assert.True(File.Exists(path + ".previous"));
            Assert.True(new FileInfo(path).Length <= 512);
            Assert.True(new FileInfo(path + ".previous").Length <= 512);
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
            "into-focus-diagnostic-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
