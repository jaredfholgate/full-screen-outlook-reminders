namespace FullScreenOutlookReminders.Core;

public sealed class ReminderWindowQueue
{
    private readonly Queue<(CalendarEvent Event, bool IsManual)> reminders = [];
    private readonly HashSet<string> pendingKeys = new(StringComparer.Ordinal);
    private string? activeKey;

    public bool HasActive => activeKey is not null;

    public bool TryEnqueue(
        CalendarEvent calendarEvent,
        bool isManualPreview = false)
    {
        var key = ReminderPolicy.EventKey(calendarEvent);
        if (key == activeKey) return false;
        if (!pendingKeys.Add(key))
        {
            if (!isManualPreview) return false;
            var promoted = false;
            var count = reminders.Count;
            for (var index = 0; index < count; index++)
            {
                var item = reminders.Dequeue();
                if (ReminderPolicy.EventKey(item.Event) == key)
                {
                    item = (item.Event, true);
                    promoted = true;
                }
                reminders.Enqueue(item);
            }
            return promoted;
        }
        reminders.Enqueue((calendarEvent, isManualPreview));
        return true;
    }

    public bool TryActivateNext(out CalendarEvent? calendarEvent)
        => TryActivateNext(out calendarEvent, out _, allowAutomatic: true);

    public bool TryActivateNext(
        out CalendarEvent? calendarEvent,
        out bool isManualPreview,
        bool allowAutomatic)
    {
        if (activeKey is not null || reminders.Count == 0)
        {
            calendarEvent = null;
            isManualPreview = false;
            return false;
        }
        var attempts = reminders.Count;
        for (var index = 0; index < attempts; index++)
        {
            var item = reminders.Dequeue();
            if (allowAutomatic || item.IsManual)
            {
                calendarEvent = item.Event;
                isManualPreview = item.IsManual;
                activeKey = ReminderPolicy.EventKey(calendarEvent);
                pendingKeys.Remove(activeKey);
                return true;
            }
            reminders.Enqueue(item);
        }
        calendarEvent = null;
        isManualPreview = false;
        return false;
    }

    public bool IsActive(CalendarEvent calendarEvent) =>
        activeKey == ReminderPolicy.EventKey(calendarEvent);

    public void CompleteActive() => activeKey = null;
}
