using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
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
    private const int NcHitTest = 0x0084;
    private const int HitLeft = 10;
    private const int HitRight = 11;
    private const int HitTop = 12;
    private const int HitTopLeft = 13;
    private const int HitTopRight = 14;
    private const int HitBottom = 15;
    private const int HitBottomLeft = 16;
    private const int HitBottomRight = 17;
    private const int DefaultDpi = 96;
    private const int FlyoutGap = 8;
    private const double ResizeBorder = 8;
    private readonly Action<CalendarEvent> meetingSelected;
    private readonly Action<CalendarEvent> outlookSelected;
    private readonly Action<System.Drawing.Point> showContextMenu;
    private readonly Action unpinRequested;
    private readonly Func<TrayFlyoutBounds?> pinnedBounds;
    private readonly Action<TrayFlyoutBounds> savePinnedBounds;
    private readonly DispatcherTimer saveTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(500),
    };
    private System.Drawing.Point? anchor;
    private int iconRadius;
    private TrayFlyoutItem[] lastItems = [];
    private bool lastHasCalendarData;
    private bool hasRenderedContents;
    private bool applyingPinnedBounds;

    public TrayFlyoutWindow(
        Action<CalendarEvent> meetingSelected,
        Action<CalendarEvent> outlookSelected,
        Action<System.Drawing.Point> showContextMenu,
        Action unpinRequested,
        Func<TrayFlyoutBounds?> pinnedBounds,
        Action<TrayFlyoutBounds> savePinnedBounds)
    {
        this.meetingSelected = meetingSelected;
        this.outlookSelected = outlookSelected;
        this.showContextMenu = showContextMenu;
        this.unpinRequested = unpinRequested;
        this.pinnedBounds = pinnedBounds;
        this.savePinnedBounds = savePinnedBounds;
        InitializeComponent();
        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            PersistPinnedBounds();
        };
        LocationChanged += (_, _) => SchedulePinnedBoundsSave();
        SizeChanged += (_, _) => SchedulePinnedBoundsSave();
        Closing += (_, _) =>
        {
            saveTimer.Stop();
            PersistPinnedBounds();
        };
    }

    public bool IsPinned { get; private set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(
                new WindowInteropHelper(this).Handle)?
            .AddHook(WindowProc);
    }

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
        SetAutomaticSizeLimits(screen, dpi);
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
                MoveNative(position.Left, position.Top);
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
            .Select(meeting => CreateItem(
                meeting,
                privacyMode,
                clockFormat,
                meeting.Start <= now && meeting.End > now))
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

    private static TrayFlyoutItem CreateItem(
        CalendarEvent meeting,
        bool privacyMode,
        string? clockFormat,
        bool inProgress)
    {
        var label = MeetingPrivacy.TrayLabel(
            meeting,
            privacyMode,
            clockFormat);
        var status = TrayMeetingStyle.StatusDescription(meeting);
        return new TrayFlyoutItem(
            meeting,
            label,
            inProgress ? $"{status}, in progress: {label}" : $"{status}: {label}",
            TrayMeetingStyle.StatusGlyph(meeting),
            status,
            TrayMeetingStyle.StatusColor(meeting),
            TrayMeetingStyle.CalendarColor(meeting.CalendarColor),
            inProgress ? Visibility.Visible : Visibility.Collapsed,
            M365Origins.IsOutlookWebLink(meeting.OutlookWebLink)
                ? Visibility.Visible
                : Visibility.Collapsed,
            inProgress
                ? $"Open full-screen reminder for {label}"
                : $"Preview {label}");
    }

    private void SetAutomaticSizeLimits(Screen screen, uint dpi)
    {
        if (IsPinned) return;
        MaxWidth = Math.Max(320, screen.WorkingArea.Width * DefaultDpi / (double)dpi);
        MaxHeight = Math.Max(
            180,
            screen.WorkingArea.Height * DefaultDpi / (double)dpi - FlyoutGap * 2);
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
        MoveNative(position.X, position.Y);
    }

    private void MoveNative(int left, int top)
    {
        _ = SetWindowPos(
            new WindowInteropHelper(this).Handle,
            IntPtr.Zero,
            left,
            top,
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
        if (sender is Button { Tag: CalendarEvent meeting })
        {
            meetingSelected(meeting);
        }
    }

    private void ReminderAction_Click(object sender, RoutedEventArgs e) =>
        Meeting_Click(sender, e);

    private void OutlookAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CalendarEvent meeting })
        {
            outlookSelected(meeting);
        }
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
        if (!IsPinned)
        {
            IsPinned = true;
            SizeToContent = SizeToContent.Manual;
            Width = ActualWidth;
            Height = ActualHeight;
            var pinScreen = Screen.FromPoint(anchor ?? System.Windows.Forms.Cursor.Position);
            SetPinnedSizeLimits(pinScreen, MonitorDpi(
                new System.Drawing.Point(
                    pinScreen.Bounds.Left + pinScreen.Bounds.Width / 2,
                    pinScreen.Bounds.Top + pinScreen.Bounds.Height / 2)));
            ResizeMode = ResizeMode.CanResize;
            PinButton.Content = "Unpin";
            System.Windows.Automation.AutomationProperties.SetName(
                PinButton,
                "Unpin flyout");
            FlyoutHeader.Cursor = System.Windows.Input.Cursors.SizeAll;
            RestorePinnedBounds();
            SchedulePinnedBoundsSave();
            return;
        }

        PersistPinnedBounds();
        IsPinned = false;
        unpinRequested();
    }

    private void RestorePinnedBounds()
    {
        if (pinnedBounds() is not { } saved)
        {
            return;
        }
        applyingPinnedBounds = true;
        var savedPoint = new System.Drawing.Point(
            saved.Left + saved.Width / 2,
            saved.Top + saved.Height / 2);
        var screen = Screen.AllScreens.FirstOrDefault(candidate =>
            candidate.Bounds.Contains(savedPoint)) ?? Screen.PrimaryScreen!;
        var dpi = MonitorDpi(new System.Drawing.Point(
            screen.Bounds.Left + screen.Bounds.Width / 2,
            screen.Bounds.Top + screen.Bounds.Height / 2));
        var restored = TrayFlyoutBoundsPolicy.Restore(
            saved,
            Rect(screen.WorkingArea),
            dpi);
        SetPinnedSizeLimits(screen, dpi);
        Width = restored.Width * DefaultDpi / (double)dpi;
        Height = restored.Height * DefaultDpi / (double)dpi;
        UpdateLayout();
        _ = SetWindowPos(
            new WindowInteropHelper(this).Handle,
            IntPtr.Zero,
            restored.Left,
            restored.Top,
            restored.Width,
            restored.Height,
            NoActivate | NoZOrder);
        Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            () => applyingPinnedBounds = false);
    }

    private void SetPinnedSizeLimits(Screen screen, uint dpi)
    {
        MaxWidth = screen.WorkingArea.Width * DefaultDpi / (double)dpi;
        MaxHeight = screen.WorkingArea.Height * DefaultDpi / (double)dpi;
        MinWidth = Math.Min(320, MaxWidth);
        MinHeight = Math.Min(180, MaxHeight);
    }

    private void SchedulePinnedBoundsSave()
    {
        if (!IsPinned || applyingPinnedBounds) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void PersistPinnedBounds()
    {
        if (!IsPinned || !IsVisible) return;
        saveTimer.Stop();
        if (!GetWindowRect(
                new WindowInteropHelper(this).Handle,
                out var bounds))
        {
            return;
        }
        var center = new System.Drawing.Point(
            bounds.Left + (bounds.Right - bounds.Left) / 2,
            bounds.Top + (bounds.Bottom - bounds.Top) / 2);
        savePinnedBounds(new TrayFlyoutBounds(
            bounds.Left,
            bounds.Top,
            bounds.Right - bounds.Left,
            bounds.Bottom - bounds.Top,
            MonitorDpi(center)));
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

    private IntPtr WindowProc(
        IntPtr handle,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message != NcHitTest || !IsPinned)
        {
            return IntPtr.Zero;
        }
        var x = unchecked((short)((long)lParam & 0xffff));
        var y = unchecked((short)(((long)lParam >> 16) & 0xffff));
        var point = PointFromScreen(new System.Windows.Point(x, y));
        var left = point.X <= ResizeBorder;
        var right = point.X >= ActualWidth - ResizeBorder;
        var top = point.Y <= ResizeBorder;
        var bottom = point.Y >= ActualHeight - ResizeBorder;
        var hit = (left, right, top, bottom) switch
        {
            (true, _, true, _) => HitTopLeft,
            (_, true, true, _) => HitTopRight,
            (true, _, _, true) => HitBottomLeft,
            (_, true, _, true) => HitBottomRight,
            (true, _, _, _) => HitLeft,
            (_, true, _, _) => HitRight,
            (_, _, true, _) => HitTop,
            (_, _, _, true) => HitBottom,
            _ => 0,
        };
        if (hit == 0)
        {
            return IntPtr.Zero;
        }
        handled = true;
        return new IntPtr(hit);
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
        string Label,
        string AccessibleLabel,
        string StatusGlyph,
        string StatusDescription,
        string StatusBrush,
        string? CalendarBrush,
        Visibility InProgressVisibility,
        Visibility OutlookVisibility,
        string ReminderActionLabel)
    {
        public override string ToString() => AccessibleLabel;
    }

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
