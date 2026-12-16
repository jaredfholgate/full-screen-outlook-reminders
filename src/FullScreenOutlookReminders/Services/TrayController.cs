using System.Drawing;
using System.Windows.Forms;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly Icon? applicationIcon;
    private readonly Icon? pausedIcon;
    private readonly ContextMenuStrip menu = new();
    private readonly Action showSettings;
    private readonly Action refresh;
    private readonly Action signIn;
    private readonly Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> events;
    private readonly Action<CalendarEvent> preview;
    private readonly Func<string?> pauseStatus;
    private readonly Action<TimeSpan?> pause;
    private readonly Action resume;
    private readonly Func<string> clockFormat;
    private readonly Func<bool> privacyMode;
    private readonly Func<string> clickAction;
    private readonly Action exit;
    private readonly TrayFlyoutWindow flyout;
    private readonly TrayHoverPolicy hoverPolicy = new(TimeSpan.FromMilliseconds(350));
    private readonly DispatcherTimer hoverTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(100),
    };
    private Rectangle iconHoverBounds;

    public TrayController(
        Action showSettings,
        Action refresh,
        Action signIn,
        Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> events,
        Action<CalendarEvent> preview,
        Func<string?> pauseStatus,
        Action<TimeSpan?> pause,
        Action resume,
        Func<string> clockFormat,
        Func<bool> privacyMode,
        Func<string> clickAction,
        Action exit)
    {
        this.showSettings = showSettings;
        this.refresh = refresh;
        this.signIn = signIn;
        this.events = events;
        this.preview = preview;
        this.pauseStatus = pauseStatus;
        this.pause = pause;
        this.resume = resume;
        this.clockFormat = clockFormat;
        this.privacyMode = privacyMode;
        this.clickAction = clickAction;
        this.exit = exit;
        applicationIcon = Environment.ProcessPath is { } processPath
            ? Icon.ExtractAssociatedIcon(processPath)
            : null;
        pausedIcon = AppIconProvider.PausedTrayIcon;
        menu.Opening += (_, _) =>
        {
            HideFlyout();
            BuildMenu();
        };
        flyout = new TrayFlyoutWindow(SelectFlyoutMeeting);
        hoverTimer.Tick += (_, _) => PollHover();
        BuildMenu();
        icon = new NotifyIcon
        {
            Icon = applicationIcon ?? SystemIcons.Application,
            Text = "Into Focus",
            ContextMenuStrip = menu,
            Visible = true,
        };
        icon.MouseClick += (_, args) =>
        {
            HideFlyout();
            if (args.Button != MouseButtons.Left) return;
            var action = clickAction();
            if (TrayClickPolicy.ShowsSettings(action))
            {
                showSettings();
                return;
            }
            if (TrayClickPolicy.ShowsContextMenu(action))
            {
                menu.Show(Cursor.Position);
                return;
            }
            var calendar = events();
            var meeting = TrayClickPolicy.SelectMeeting(
                action,
                calendar.Events,
                DateTimeOffset.UtcNow);
            if (calendar.HasCalendarData && meeting is not null)
            {
                preview(meeting);
                return;
            }
            icon.ShowBalloonTip(
                3000,
                "Into Focus",
                calendar.HasCalendarData
                    ? "No upcoming eligible meetings."
                    : "The calendar is still loading. Try again shortly.",
                ToolTipIcon.Info);
        };
        icon.MouseMove += (_, _) => ShowFlyout();
    }

    private void BuildMenu()
    {
        menu.Items.Clear();
        var calendar = events();
        var now = DateTimeOffset.UtcNow;
        if (!calendar.HasCalendarData)
        {
            menu.Items.Add(new ToolStripMenuItem("Calendar not loaded yet") { Enabled = false });
        }
        else if (calendar.Events.Count == 0)
        {
            menu.Items.Add(new ToolStripMenuItem("No upcoming meetings") { Enabled = false });
        }
        else
        {
            foreach (var meeting in calendar.Events)
            {
                var inProgress = meeting.Start <= now && meeting.End > now;
                var label = MeetingPrivacy.TrayLabel(
                    meeting,
                    privacyMode(),
                    clockFormat(),
                    inProgress);
                var item = new ToolStripMenuItem(
                    label,
                    null,
                    (_, _) => preview(meeting));
                if (inProgress) item.AccessibleName = $"In progress: {label}";
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new ToolStripSeparator());
        if (pauseStatus() is { } paused)
        {
            menu.Items.Add(new ToolStripMenuItem(paused) { Enabled = false });
            menu.Items.Add("Resume all reminders", null, (_, _) => resume());
            menu.Items.Add(new ToolStripSeparator());
        }
        else
        {
            var pauseMenu = new ToolStripMenuItem("Pause all reminders");
            foreach (var choice in PausePolicy.Choices)
            {
                pauseMenu.DropDownItems.Add(
                    choice.Label,
                    null,
                    (_, _) => pause(choice.Duration));
            }
            menu.Items.Add(pauseMenu);
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add("Open settings", null, (_, _) => showSettings());
        menu.Items.Add("Refresh calendar", null, (_, _) => refresh());
        menu.Items.Add("Sign in or retry", null, (_, _) => signIn());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());
    }

    public void UpdatePauseState(string? paused)
    {
        icon.Icon = paused is null
            ? applicationIcon ?? SystemIcons.Application
            : pausedIcon ?? applicationIcon ?? SystemIcons.Application;
        icon.Text = paused is null
            ? "Into Focus"
            : "Into Focus - paused";
    }

    private void ShowFlyout()
    {
        var cursor = Cursor.Position;
        var radius = Math.Max(16, SystemInformation.SmallIconSize.Width);
        var cursorBounds = new Rectangle(
            cursor.X - radius,
            cursor.Y - radius,
            radius * 2,
            radius * 2);
        if (flyout.IsVisible)
        {
            iconHoverBounds = Rectangle.Union(iconHoverBounds, cursorBounds);
            return;
        }

        iconHoverBounds = cursorBounds;
        hoverPolicy.Reset();
        var calendar = events();
        flyout.ShowAt(
            cursor,
            calendar.HasCalendarData,
            calendar.Events,
            privacyMode(),
            clockFormat());
        hoverTimer.Start();
    }

    private void PollHover()
    {
        var cursor = Cursor.Position;
        if (!hoverPolicy.ShouldClose(
                iconHoverBounds.Contains(cursor),
                flyout.ContainsScreenPoint(cursor),
                DateTimeOffset.UtcNow))
        {
            return;
        }
        HideFlyout();
    }

    private void SelectFlyoutMeeting(CalendarEvent meeting)
    {
        HideFlyout();
        preview(meeting);
    }

    private void HideFlyout()
    {
        hoverTimer.Stop();
        hoverPolicy.Reset();
        flyout.Hide();
        iconHoverBounds = Rectangle.Empty;
    }

    public void Dispose()
    {
        hoverTimer.Stop();
        icon.Visible = false;
        icon.Dispose();
        applicationIcon?.Dispose();
        pausedIcon?.Dispose();
        flyout.Close();
        menu.Dispose();
    }
}
