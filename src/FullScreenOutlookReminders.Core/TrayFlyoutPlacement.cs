namespace FullScreenOutlookReminders.Core;

public static class TrayFlyoutPlacement
{
    public static TrayFlyoutPoint Place(
        TrayFlyoutPoint anchor,
        int width,
        int height,
        int iconRadius,
        int gap,
        TrayFlyoutRect screen,
        TrayFlyoutRect workingArea)
    {
        var edge = TaskbarEdge(screen, workingArea, anchor);
        var point = edge switch
        {
            Edge.Top => new TrayFlyoutPoint(
                anchor.X - width / 2,
                anchor.Y + iconRadius + gap),
            Edge.Left => new TrayFlyoutPoint(
                anchor.X + iconRadius + gap,
                anchor.Y - height / 2),
            Edge.Right => new TrayFlyoutPoint(
                anchor.X - iconRadius - gap - width,
                anchor.Y - height / 2),
            _ => new TrayFlyoutPoint(
                anchor.X - width / 2,
                anchor.Y - iconRadius - gap - height),
        };
        return new TrayFlyoutPoint(
            Math.Clamp(
                point.X,
                workingArea.Left,
                Math.Max(workingArea.Left, workingArea.Right - width)),
            Math.Clamp(
                point.Y,
                workingArea.Top,
                Math.Max(workingArea.Top, workingArea.Bottom - height)));
    }

    private static Edge TaskbarEdge(
        TrayFlyoutRect screen,
        TrayFlyoutRect workingArea,
        TrayFlyoutPoint anchor)
    {
        var gaps = new[]
        {
            (workingArea.Left - screen.Left, Edge.Left),
            (workingArea.Top - screen.Top, Edge.Top),
            (screen.Right - workingArea.Right, Edge.Right),
            (screen.Bottom - workingArea.Bottom, Edge.Bottom),
        };
        var largest = gaps.Max(value => value.Item1);
        if (largest > 0)
        {
            return gaps.First(value => value.Item1 == largest).Item2;
        }

        var distances = new[]
        {
            (Math.Abs(anchor.X - screen.Left), Edge.Left),
            (Math.Abs(anchor.Y - screen.Top), Edge.Top),
            (Math.Abs(screen.Right - anchor.X), Edge.Right),
            (Math.Abs(screen.Bottom - anchor.Y), Edge.Bottom),
        };
        return distances.MinBy(value => value.Item1)!.Item2;
    }

    private enum Edge
    {
        Bottom,
        Top,
        Left,
        Right,
    }
}

public readonly record struct TrayFlyoutPoint(int X, int Y);

public readonly record struct TrayFlyoutRect(
    int Left,
    int Top,
    int Right,
    int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}
