using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders;

public partial class ReminderWindow : Window
{
    private readonly Rectangle? screenBounds;
    private readonly int snoozeSeconds;
    private readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250),
    };
    private readonly TimeSpan? autoDismiss;
    private readonly DateTimeOffset openedAt = DateTimeOffset.UtcNow;
    private CalendarEvent calendarEvent;
    private bool isPaused;
    private string clockFormat;

    public ReminderWindow(
        CalendarEvent calendarEvent,
        Rectangle? screenBounds = null,
        int snoozeSeconds = 60,
        TimeSpan? autoDismiss = null,
        string? clockFormat = null,
        bool isManualPreview = false)
    {
        InitializeComponent();
        this.screenBounds = screenBounds;
        this.snoozeSeconds = snoozeSeconds;
        this.autoDismiss = autoDismiss;
        this.calendarEvent = calendarEvent;
        this.clockFormat = TimeFormatPolicy.Normalize(clockFormat);
        ShowMeeting(
            calendarEvent,
            [calendarEvent],
            privacyMode: false,
            privacyRevealed: false,
            isPaused: false,
            this.clockFormat,
            isManualPreview);
        timer.Tick += Timer_Tick;
        Loaded += (_, _) =>
        {
            PlaceOnScreen();
            UpdateCountdown();
            timer.Start();
        };
    }

    public event Action? Dismissed;
    public event Action<CalendarEvent>? Snoozed;
    public event Action<CalendarEvent>? JoinRequested;
    public event Action<CalendarEvent>? OpenOutlookRequested;
    public event Action<CalendarEvent>? MeetingSelected;
    public event Action? RevealRequested;
    public event Action<TimeSpan?>? PauseRequested;
    public event Action? ResumeRequested;

    public void ShowMeeting(
        CalendarEvent selected,
        IReadOnlyList<CalendarEvent> group,
        bool privacyMode,
        bool privacyRevealed,
        bool isPaused,
        string? clockFormat = null,
        bool isManualPreview = false)
    {
        calendarEvent = selected;
        this.isPaused = isPaused;
        this.clockFormat = TimeFormatPolicy.Normalize(
            clockFormat ?? this.clockFormat);
        var showDetails = !privacyMode || privacyRevealed;
        SubjectText.Text = MeetingPrivacy.Subject(
            selected,
            privacyMode,
            privacyRevealed);
        var end = selected.End.ToLocalTime();
        var start = selected.Start.ToLocalTime();
        DetailsText.Text = string.Join(
            "\n",
            new[]
            {
                $"{start:dddd, d MMMM} · " +
                TimeFormatPolicy.FormatTime(start, this.clockFormat) +
                "-" +
                TimeFormatPolicy.FormatTime(end, this.clockFormat),
                showDetails ? selected.Location : null,
                showDetails ? selected.Organizer : null,
                showDetails ? selected.CalendarName : null,
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
        var primaryAction = ReminderActionPolicy.Select(selected);
        PrimaryActionButton.Visibility = primaryAction == ReminderPrimaryAction.None
            ? Visibility.Collapsed
            : Visibility.Visible;
        PrimaryActionButton.Content = primaryAction switch
        {
            ReminderPrimaryAction.OpenCalendarItem => "Open calendar item",
            _ => "Join meeting",
        };
        MeetingLinkStatusText.Text = primaryAction switch
        {
            ReminderPrimaryAction.JoinMeeting => string.Empty,
            ReminderPrimaryAction.OpenCalendarItem => "This event has no meeting link.",
            _ => "This event has no meeting link, and Outlook did not provide a link to the event.",
        };
        MeetingLinkStatusText.Visibility =
            primaryAction == ReminderPrimaryAction.JoinMeeting
                ? Visibility.Collapsed
                : Visibility.Visible;
        OpenOutlookButton.Visibility = M365Origins.IsOutlookWebLink(
            selected.OutlookWebLink) &&
            primaryAction == ReminderPrimaryAction.JoinMeeting
            ? Visibility.Visible
            : Visibility.Collapsed;
        var peers = group
            .Where(candidate =>
                ReminderPolicy.EventKey(candidate) != ReminderPolicy.EventKey(selected))
            .Select(candidate => new PeerMeetingOption(
                candidate,
                TimeFormatPolicy.FormatTime(
                    candidate.Start.ToLocalTime(),
                    this.clockFormat) +
                "  " +
                MeetingPrivacy.Subject(candidate, privacyMode, privacyRevealed),
                MeetingPrivacy.Tooltip(
                    candidate,
                    privacyMode,
                    privacyRevealed,
                    this.clockFormat)))
            .ToArray();
        OverlappingItems.ItemsSource = peers;
        OverlappingPanel.Visibility =
            peers.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        RevealButton.Visibility =
            privacyMode && !privacyRevealed ? Visibility.Visible : Visibility.Collapsed;
        PauseResumeButton.Content = isPaused
            ? "Resume all reminders"
            : "Pause all reminders";
        EscapeHintText.Text = ReminderClosePolicy.EscapeHint(isManualPreview);
        CloseButton.Content = ReminderClosePolicy.ActionLabel(isManualPreview);
        Icon = isPaused
            ? AppIconProvider.PausedWindowIcon
            : AppIconProvider.NormalWindowIcon;
        UpdateCountdown();
    }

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
        StartLabel.Text = calendarEvent.Start <= now
            ? "Meeting started"
            : "Meeting starts in";
        SnoozeButton.Visibility =
            SnoozePolicy.GetNextWake(calendarEvent.Start, now, snoozeSeconds) is null
                ? Visibility.Collapsed
                : Visibility.Visible;
    }

    private void PrimaryAction_Click(object sender, RoutedEventArgs e)
    {
        switch (ReminderActionPolicy.Select(calendarEvent))
        {
            case ReminderPrimaryAction.JoinMeeting:
                JoinRequested?.Invoke(calendarEvent);
                break;
            case ReminderPrimaryAction.OpenCalendarItem:
                OpenOutlookRequested?.Invoke(calendarEvent);
                break;
        }
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        if (SnoozePolicy.GetNextWake(
                calendarEvent.Start,
                DateTimeOffset.UtcNow,
                snoozeSeconds) is not null)
        {
            Snoozed?.Invoke(calendarEvent);
        }
    }

    private void OpenOutlook_Click(object sender, RoutedEventArgs e)
    {
        if (M365Origins.IsOutlookWebLink(calendarEvent.OutlookWebLink))
            OpenOutlookRequested?.Invoke(calendarEvent);
    }

    private void OverlappingMeeting_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PeerMeetingOption peer })
            MeetingSelected?.Invoke(peer.Event);
    }

    private void Reveal_Click(object sender, RoutedEventArgs e) =>
        RevealRequested?.Invoke();

    private void PauseResume_Click(object sender, RoutedEventArgs e)
    {
        if (isPaused)
        {
            ResumeRequested?.Invoke();
            return;
        }
        var menu = new System.Windows.Controls.ContextMenu();
        foreach (var choice in PausePolicy.Choices)
            menu.Items.Add(PauseMenuItem(choice.Label, choice.Duration));
        menu.PlacementTarget = PauseResumeButton;
        menu.IsOpen = true;
    }

    private System.Windows.Controls.MenuItem PauseMenuItem(string label, TimeSpan? duration)
    {
        var item = new System.Windows.Controls.MenuItem { Header = label };
        item.Click += (_, _) => PauseRequested?.Invoke(duration);
        return item;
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

    public void CaptureToPng(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Measure(new System.Windows.Size(ActualWidth, ActualHeight));
        var width = Math.Max(1, (int)Math.Ceiling(ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(ActualHeight));
        var bitmap = new RenderTargetBitmap(
            width,
            height,
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(this);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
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

    public sealed record PeerMeetingOption(
        CalendarEvent Event,
        string Label,
        string ToolTip);
}
