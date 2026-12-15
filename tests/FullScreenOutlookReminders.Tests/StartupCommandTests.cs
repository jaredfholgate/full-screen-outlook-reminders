using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class StartupCommandTests
{
    [Fact]
    public void Build_QuotesExecutableAndUsesSupervisorArgument()
    {
        const string path = @"C:\Program Files\Outlook Reminders\OutlookReminders.exe";

        Assert.Equal(
            "\"C:\\Program Files\\Outlook Reminders\\OutlookReminders.exe\" --supervisor",
            StartupCommand.Build(path));
    }
}
