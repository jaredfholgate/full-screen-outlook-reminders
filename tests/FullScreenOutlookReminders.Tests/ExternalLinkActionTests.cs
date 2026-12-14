using System.ComponentModel;
using System.Diagnostics;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ExternalLinkActionTests
{
    [Fact]
    public void ShellDispatchCountsNullProcessAsSuccessful()
    {
        ProcessStartInfo? dispatched = null;
        var failure = false;

        var result = ExternalLinkLauncher.TryOpen(
            "https://outlook.office.com/calendar/applink/item/fictional",
            "Outlook calendar item",
            _ => failure = true,
            info =>
            {
                dispatched = info;
                return null;
            });

        Assert.True(result);
        Assert.False(failure);
        Assert.NotNull(dispatched);
        Assert.True(dispatched.UseShellExecute);
        Assert.Equal(
            "https://outlook.office.com/calendar/applink/item/fictional",
            dispatched.FileName);
    }

    [Fact]
    public void ShellDispatchFailureIsReportedAndPreservesAction()
    {
        string? reported = null;

        var result = ExternalLinkLauncher.TryOpen(
            "https://outlook.office.com/calendar/applink/item/fictional",
            "Outlook calendar item",
            message => reported = message,
            _ => throw new Win32Exception(1155, "No browser is associated."));

        Assert.False(result);
        Assert.Contains("Outlook calendar item", reported);
        Assert.Contains("No browser is associated.", reported);
    }

    [Fact]
    public void UnexpectedLauncherFailureIsNotSwallowed()
    {
        Assert.Throws<IOException>(() =>
            ExternalLinkLauncher.TryOpen(
                "https://outlook.office.com/calendar/applink/item/fictional",
                "Outlook calendar item",
                _ => { },
                _ => throw new IOException("probe")));
    }

    [Fact]
    public void SuccessfulActionDismissesOnceAndSuppressesRepeat()
    {
        var lifecycle = new ReminderActionLifecycle();
        var launches = 0;
        var dismissals = 0;

        Assert.True(lifecycle.TryRun(
            () =>
            {
                launches++;
                return true;
            },
            () => dismissals++));
        Assert.False(lifecycle.TryRun(() => true, () => dismissals++));

        Assert.Equal(1, launches);
        Assert.Equal(1, dismissals);
    }

    [Fact]
    public void FailedActionCanRetryAndResetForSelectedOverlap()
    {
        var lifecycle = new ReminderActionLifecycle();
        var dismissals = 0;
        var succeeds = false;

        Assert.False(lifecycle.TryRun(
            () => succeeds,
            () => dismissals++));
        succeeds = true;
        Assert.True(lifecycle.TryRun(
            () => succeeds,
            () => dismissals++));
        lifecycle.Reset();
        Assert.True(lifecycle.TryRun(
            () => true,
            () => dismissals++));

        Assert.Equal(2, dismissals);
    }

    [Fact]
    public void SelectedOutlookEventReachesLauncherAndDismissesOnDispatch()
    {
        var lifecycle = new ReminderActionLifecycle();
        var first = M365Origins.CalendarItemUrl(
            null,
            "occurrence/A+B=",
            "https://outlook.office.com");
        var second = M365Origins.CalendarItemUrl(
            "https://outlook.cloud.microsoft/owa/?itemid=shared%2Fitem%3D",
            "ignored",
            "https://outlook.office.com");
        var launched = new List<string?>();
        var dismissals = 0;

        Assert.True(lifecycle.TryRun(
            () => ExternalLinkLauncher.TryOpen(
                first!,
                "Outlook calendar item",
                _ => { },
                info =>
                {
                    launched.Add(info.FileName);
                    return null;
                }),
            () => dismissals++));
        lifecycle.Reset();
        Assert.True(lifecycle.TryRun(
            () => ExternalLinkLauncher.TryOpen(
                second!,
                "Outlook calendar item",
                _ => { },
                info =>
                {
                    launched.Add(info.FileName);
                    return null;
                }),
            () => dismissals++));

        Assert.Equal(
            new[]
            {
                "https://outlook.office.com/calendar/applink/item/occurrence%2FA%2BB%3D",
                "https://outlook.cloud.microsoft/calendar/applink/item/shared%2Fitem%3D",
            },
            launched);
        Assert.Equal(2, dismissals);
    }
}
