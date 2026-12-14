namespace FullScreenOutlookReminders.Core;

public enum ReminderPrimaryAction
{
    None,
    JoinMeeting,
    OpenCalendarItem,
}

public static class ReminderActionPolicy
{
    public static ReminderPrimaryAction Select(CalendarEvent calendarEvent)
    {
        if (JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl))
            return ReminderPrimaryAction.JoinMeeting;
        return M365Origins.IsOutlookWebLink(calendarEvent.OutlookWebLink)
            ? ReminderPrimaryAction.OpenCalendarItem
            : ReminderPrimaryAction.None;
    }
}
