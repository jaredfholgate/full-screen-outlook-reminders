namespace FullScreenOutlookReminders.Core;

public static class TrayFlyoutBoundsPolicy
{
    public static TrayFlyoutBounds Restore(
        TrayFlyoutBounds saved,
        TrayFlyoutRect workingArea,
        uint currentDpi)
    {
        var dpi = saved.Dpi == 0 ? currentDpi : saved.Dpi;
        var scale = currentDpi / (double)dpi;
        var minimumWidth = (int)Math.Ceiling(320 * currentDpi / 96d);
        var minimumHeight = (int)Math.Ceiling(180 * currentDpi / 96d);
        var width = Math.Clamp(
            (int)Math.Round(saved.Width * scale),
            Math.Min(minimumWidth, workingArea.Width),
            workingArea.Width);
        var height = Math.Clamp(
            (int)Math.Round(saved.Height * scale),
            Math.Min(minimumHeight, workingArea.Height),
            workingArea.Height);
        return new TrayFlyoutBounds(
            Math.Clamp(
                saved.Left,
                workingArea.Left,
                Math.Max(workingArea.Left, workingArea.Right - width)),
            Math.Clamp(
                saved.Top,
                workingArea.Top,
                Math.Max(workingArea.Top, workingArea.Bottom - height)),
            width,
            height,
            currentDpi);
    }
}
