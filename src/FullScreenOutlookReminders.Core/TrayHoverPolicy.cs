namespace FullScreenOutlookReminders.Core;

public sealed class TrayHoverPolicy(
    TimeSpan openDelay,
    TimeSpan closeDelay)
{
    private DateTimeOffset? hoverSince;
    private DateTimeOffset? outsideSince;

    public static bool ShouldDismissAfterAction(bool isPinned) =>
        !isPinned;

    public bool ShouldOpen(
        bool pointerOverIcon,
        DateTimeOffset now)
    {
        if (!pointerOverIcon)
        {
            hoverSince = null;
            return false;
        }

        hoverSince ??= now;
        return now - hoverSince >= openDelay;
    }

    public bool ShouldClose(
        bool pointerOverIcon,
        bool pointerOverFlyout,
        DateTimeOffset now,
        bool isPinned = false)
    {
        if (isPinned || pointerOverIcon || pointerOverFlyout)
        {
            outsideSince = null;
            return false;
        }

        outsideSince ??= now;
        return now - outsideSince >= closeDelay;
    }

    public void Reset()
    {
        hoverSince = null;
        outsideSince = null;
    }
}
