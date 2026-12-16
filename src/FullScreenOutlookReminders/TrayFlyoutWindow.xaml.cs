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
    private readonly Action<CalendarEvent> meetingSelected;

    public TrayFlyoutWindow(Action<CalendarEvent> meetingSelected)
    {
        this.meetingSelected = meetingSelected;
        InitializeComponent();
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
        bool hasCalendarData,
        IReadOnlyList<CalendarEvent> events,
        bool privacyMode,
        string? clockFormat)
    {
        var now = DateTimeOffset.UtcNow;
        var visibleEvents = hasCalendarData ? events : [];
        MeetingItems.ItemsSource = visibleEvents
            .Select(meeting => new TrayFlyoutItem(
                meeting,
                MeetingPrivacy.TrayLabel(
                    meeting,
                    privacyMode,
                    clockFormat,
                    meeting.Start <= now && meeting.End > now)))
            .ToArray();
        EmptyText.Visibility = visibleEvents.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        EmptyText.Text = hasCalendarData
            ? "No upcoming meetings"
            : "Calendar not loaded yet";
        MeetingScroller.Visibility = visibleEvents.Count == 0
            ? Visibility.Collapsed
            : Visibility.Visible;

        Opacity = 0;
        if (!IsVisible)
        {
            Show();
        }
        UpdateLayout();
        Position(anchor);
        Opacity = 1;
    }

    private void Position(System.Drawing.Point anchor)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var scale = GetDpiForWindow(handle) / 96d;
        var width = (int)Math.Ceiling(ActualWidth * scale);
        var height = (int)Math.Ceiling(ActualHeight * scale);
        var workingArea = Screen.FromPoint(anchor).WorkingArea;
        var left = Math.Clamp(
            anchor.X - width / 2,
            workingArea.Left,
            Math.Max(workingArea.Left, workingArea.Right - width));
        var top = anchor.Y - height - 8;
        if (top < workingArea.Top)
        {
            top = anchor.Y + 8;
        }
        top = Math.Clamp(
            top,
            workingArea.Top,
            Math.Max(workingArea.Top, workingArea.Bottom - height));
        _ = SetWindowPos(
            handle,
            IntPtr.Zero,
            left,
            top,
            0,
            0,
            NoSize | NoActivate | NoZOrder);
    }

    private void Meeting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CalendarEvent meeting })
        {
            return;
        }
        Hide();
        meetingSelected(meeting);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr handle);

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
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
