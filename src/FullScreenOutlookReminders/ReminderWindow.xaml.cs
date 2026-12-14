using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders;

public partial class ReminderWindow : Window
{
    private readonly CalendarEvent calendarEvent;
    private readonly Rectangle? screenBounds;
    private readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250),
    };
    private readonly TimeSpan? autoDismiss;
    private readonly DateTimeOffset openedAt = DateTimeOffset.UtcNow;

    public ReminderWindow(
        CalendarEvent calendarEvent,
        Rectangle? screenBounds = null,
        TimeSpan? autoDismiss = null)
    {
        InitializeComponent();
        this.calendarEvent = calendarEvent;
        this.screenBounds = screenBounds;
        this.autoDismiss = autoDismiss;
        SubjectText.Text = calendarEvent.Subject;
        StartLabel.Text = calendarEvent.Start <= DateTimeOffset.UtcNow
            ? "Meeting started"
            : "Meeting starts in";
        var end = calendarEvent.End.ToLocalTime();
        var start = calendarEvent.Start.ToLocalTime();
        DetailsText.Text = string.Join(
            "\n",
            new[]
            {
                $"{start:dddd, d MMMM · h:mm tt}–{end:h:mm tt}",
                calendarEvent.Location,
                calendarEvent.Organizer,
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
        JoinButton.IsEnabled = JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl);
        timer.Tick += Timer_Tick;
        Loaded += (_, _) =>
        {
            PlaceOnScreen();
            UpdateCountdown();
            timer.Start();
        };
    }

    public event Action? Dismissed;
    public event Action? Snoozed;
    public event Action? JoinRequested;

    private void Timer_Tick(object? sender, EventArgs e)
    {
        UpdateCountdown();
        if (autoDismiss is not null &&
            DateTimeOffset.UtcNow - openedAt >= autoDismiss)
        {
            Close();
        }
    }

    private void UpdateCountdown()
    {
        var now = DateTimeOffset.UtcNow;
        CountdownText.Text = ReminderPolicy.FormatCountdown(calendarEvent.Start, now);
        if (calendarEvent.Start <= now) StartLabel.Text = "Meeting started";
        SnoozeButton.Visibility =
            SnoozePolicy.GetNextWake(calendarEvent.Start, now) is null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    private void Join_Click(object sender, RoutedEventArgs e)
    {
        if (!JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl)) return;
        JoinRequested?.Invoke();
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        if (SnoozePolicy.GetNextWake(calendarEvent.Start, DateTimeOffset.UtcNow) is null) return;
        Snoozed?.Invoke();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => RequestDismiss();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) RequestDismiss();
    }

    private void RequestDismiss()
    {
        if (Dismissed is null) Close();
        else Dismissed.Invoke();
    }

    private void PlaceOnScreen()
    {
        if (screenBounds is not { } bounds) return;
        _ = SetWindowPos(
            new WindowInteropHelper(this).Handle,
            -1,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            0x0040);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        timer.Stop();
        base.OnClosing(e);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr window,
        int insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);
}
