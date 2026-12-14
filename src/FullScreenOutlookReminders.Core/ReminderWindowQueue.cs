namespace FullScreenOutlookReminders.Core;

public sealed class ReminderWindowQueue
{
    private readonly Queue<CalendarEvent> reminders = [];
    private readonly HashSet<string> pendingKeys = new(StringComparer.Ordinal);
    private string? activeKey;

    public bool HasActive => activeKey is not null;

    public bool TryEnqueue(CalendarEvent calendarEvent)
    {
        var key = ReminderPolicy.EventKey(calendarEvent);
        if (key == activeKey || !pendingKeys.Add(key)) return false;
        reminders.Enqueue(calendarEvent);
        return true;
    }

    public bool TryActivateNext(out CalendarEvent? calendarEvent)
    {
        if (activeKey is not null || reminders.Count == 0)
        {
            calendarEvent = null;
            return false;
        }
        calendarEvent = reminders.Dequeue();
        activeKey = ReminderPolicy.EventKey(calendarEvent);
        pendingKeys.Remove(activeKey);
        return true;
    }

    public bool IsActive(CalendarEvent calendarEvent) =>
        activeKey == ReminderPolicy.EventKey(calendarEvent);

    public void CompleteActive() => activeKey = null;
}
