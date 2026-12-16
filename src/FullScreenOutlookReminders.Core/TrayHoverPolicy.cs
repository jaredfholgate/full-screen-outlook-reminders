namespace FullScreenOutlookReminders.Core;

public sealed class TrayHoverPolicy(TimeSpan gracePeriod)
{
    private DateTimeOffset? outsideSince;

    public bool ShouldClose(
        bool pointerOverIcon,
        bool pointerOverFlyout,
        DateTimeOffset now)
    {
        if (pointerOverIcon || pointerOverFlyout)
        {
            outsideSince = null;
            return false;
        }

        outsideSince ??= now;
        return now - outsideSince >= gracePeriod;
    }

    public void Reset() => outsideSince = null;
}
