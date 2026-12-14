using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders;

public partial class ReminderWindow : Window
{
    private readonly CalendarEvent calendarEvent;
    private readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250),
    };
    private readonly TimeSpan? autoDismiss;
    private readonly DateTimeOffset openedAt = DateTimeOffset.UtcNow;

    public ReminderWindow(CalendarEvent calendarEvent, TimeSpan? autoDismiss = null)
    {
        InitializeComponent();
        this.calendarEvent = calendarEvent;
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
            UpdateCountdown();
            timer.Start();
        };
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
        if (calendarEvent.Start <= now) StartLabel.Text = "Meeting started";
    }

    private void Join_Click(object sender, RoutedEventArgs e)
    {
        if (!JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl)) return;
        Process.Start(new ProcessStartInfo(calendarEvent.JoinUrl!)
        {
            UseShellExecute = true,
        });
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        timer.Stop();
        base.OnClosing(e);
    }
}
