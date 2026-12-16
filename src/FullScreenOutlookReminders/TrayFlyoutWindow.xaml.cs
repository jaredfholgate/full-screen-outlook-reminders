using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using FullScreenOutlookReminders.Core;
using Button = System.Windows.Controls.Button;
using Screen = System.Windows.Forms.Screen;

namespace FullScreenOutlookReminders;

public partial class TrayFlyoutWindow : Window
{
    private const uint NoSize = 0x0001;
    private const uint NoActivate = 0x0010;
    private const uint NoZOrder = 0x0004;
    private const uint NearestMonitor = 0x0002;
    private const int DefaultDpi = 96;
    private const int FlyoutGap = 8;
    private readonly Action<CalendarEvent> meetingSelected;
    private readonly Action<System.Drawing.Point> showContextMenu;
    private readonly Action unpinRequested;
    private System.Drawing.Point? anchor;
    private int iconRadius;
    private TrayFlyoutItem[] lastItems = [];
    private bool lastHasCalendarData;
    private bool hasRenderedContents;

    public TrayFlyoutWindow(
        Action<CalendarEvent> meetingSelected,
        Action<System.Drawing.Point> showContextMenu,
        Action unpinRequested)
    {
        this.meetingSelected = meetingSelected;
        this.showContextMenu = showContextMenu;
        this.unpinRequested = unpinRequested;
        InitializeComponent();
    }

    public bool IsPinned { get; private set; }

    public bool ContainsScreenPoint(System.Drawing.Point point)
    {
        if (!IsVisible)
        {
            return false;
        }

        GetWindowRect(new WindowInteropHelper(this).Handle, out var bounds);
        return new Rectangle(
            bounds.Left,
            bounds.Top,
            bounds.Right - bounds.Left,
            bounds.Bottom - bounds.Top).Contains(point);
    }

    public void ShowAt(
        System.Drawing.Point anchor,
        int iconRadius,
        bool hasCalendarData,
        IReadOnlyList<CalendarEvent> events,
        bool privacyMode,
        string? clockFormat)
    {
        this.anchor = anchor;
        this.iconRadius = iconRadius;
        UpdateContents(hasCalendarData, events, privacyMode, clockFormat);
        var screen = Screen.FromPoint(anchor);
        var dpi = MonitorDpi(anchor);
        MaxHeight = Math.Min(
            MaxHeight,
            Math.Max(
                100,
                screen.WorkingArea.Height * DefaultDpi / (double)dpi - FlyoutGap * 2));
        Opacity = 0;
        Show();
        UpdateLayout();
        Position(anchor, iconRadius, screen, dpi);
        Opacity = 1;
    }

    public void Refresh(
        bool hasCalendarData,
        IReadOnlyList<CalendarEvent> events,
        bool privacyMode,
        string? clockFormat)
    {
        Rectangle? pinnedPosition = null;
        if (IsPinned &&
            IsVisible &&
            GetWindowRect(
                new WindowInteropHelper(this).Handle,
                out var currentBounds))
        {
            pinnedPosition = new Rectangle(
                currentBounds.Left,
                currentBounds.Top,
                currentBounds.Right - currentBounds.Left,
                currentBounds.Bottom - currentBounds.Top);
        }
        var changed = UpdateContents(
            hasCalendarData,
            events,
            privacyMode,
            clockFormat);
        if (!changed || anchor is not { } currentAnchor)
        {
            return;
        }
        UpdateLayout();
        if (IsPinned)
        {
            if (pinnedPosition is { } position)
            {
                _ = SetWindowPos(
                    new WindowInteropHelper(this).Handle,
                    IntPtr.Zero,
                    position.Left,
                    position.Top,
                    0,
                    0,
                    NoSize | NoActivate | NoZOrder);
            }
            return;
        }
        var screen = Screen.FromPoint(currentAnchor);
        Position(
            currentAnchor,
            iconRadius,
            screen,
            MonitorDpi(currentAnchor));
    }

    private bool UpdateContents(
        bool hasCalendarData,
        IReadOnlyList<CalendarEvent> events,
        bool privacyMode,
        string? clockFormat)
    {
        var now = DateTimeOffset.UtcNow;
        var visibleEvents = hasCalendarData ? events : [];
        var items = visibleEvents
            .Select(meeting => new TrayFlyoutItem(
                meeting,
                MeetingPrivacy.TrayLabel(
                    meeting,
                    privacyMode,
                    clockFormat,
                    meeting.Start <= now && meeting.End > now)))
            .ToArray();
        if (hasRenderedContents &&
            lastHasCalendarData == hasCalendarData &&
            lastItems.SequenceEqual(items))
        {
            return false;
        }
        hasRenderedContents = true;
        lastHasCalendarData = hasCalendarData;
        lastItems = items;
        MeetingItems.ItemsSource = items;
        EmptyText.Visibility = visibleEvents.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        EmptyText.Text = hasCalendarData
            ? "No upcoming meetings"
            : "Calendar not loaded yet";
        MeetingScroller.Visibility = visibleEvents.Count == 0
            ? Visibility.Collapsed
            : Visibility.Visible;

        return true;
    }

    private void Position(
        System.Drawing.Point anchor,
        int iconRadius,
        Screen screen,
        uint dpi)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var scale = dpi / (double)DefaultDpi;
        var width = (int)Math.Ceiling(ActualWidth * scale);
        var height = (int)Math.Ceiling(ActualHeight * scale);
        var position = TrayFlyoutPlacement.Place(
            new TrayFlyoutPoint(anchor.X, anchor.Y),
            width,
            height,
            iconRadius,
            FlyoutGap,
            Rect(screen.Bounds),
            Rect(screen.WorkingArea));
        _ = SetWindowPos(
            handle,
            IntPtr.Zero,
            position.X,
            position.Y,
            0,
            0,
            NoSize | NoActivate | NoZOrder);
    }

    private static TrayFlyoutRect Rect(Rectangle value) =>
        new(value.Left, value.Top, value.Right, value.Bottom);

    private static uint MonitorDpi(System.Drawing.Point point)
    {
        var monitor = MonitorFromPoint(
            new NativePoint { X = point.X, Y = point.Y },
            NearestMonitor);
        return monitor != IntPtr.Zero &&
               GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0
            ? dpiX
            : DefaultDpi;
    }

    private void Meeting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CalendarEvent meeting })
        {
            return;
        }
        meetingSelected(meeting);
    }

    private void Window_MouseRightButtonUp(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        showContextMenu(System.Windows.Forms.Cursor.Position);
        e.Handled = true;
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        IsPinned = !IsPinned;
        PinButton.Content = IsPinned ? "Unpin" : "Pin";
        System.Windows.Automation.AutomationProperties.SetName(
            PinButton,
            IsPinned ? "Unpin flyout" : "Pin flyout");
        FlyoutHeader.Cursor = IsPinned
            ? System.Windows.Input.Cursors.SizeAll
            : null;
        if (!IsPinned)
        {
            unpinRequested();
        }
    }

    private void Header_MouseLeftButtonDown(
        object sender,
        System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            PinButton.IsAncestorOf(source))
        {
            return;
        }
        if (IsPinned &&
            e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(
        NativePoint point,
        uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(
        IntPtr monitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(
        IntPtr handle,
        out NativeRect rectangle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr handle,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    private sealed record TrayFlyoutItem(
        CalendarEvent Event,
        string Label);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
