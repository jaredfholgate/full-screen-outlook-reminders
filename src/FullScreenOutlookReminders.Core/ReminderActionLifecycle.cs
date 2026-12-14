namespace FullScreenOutlookReminders.Core;

public sealed class ReminderActionLifecycle
{
    private bool started;

    public bool TryRun(Func<bool> action, Action succeeded)
    {
        if (started) return false;
        started = true;
        var completed = false;
        try
        {
            completed = action();
            if (completed) succeeded();
            return completed;
        }
        finally
        {
            if (!completed) started = false;
        }
    }

    public void Reset() => started = false;
}
