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
    private readonly Action<CalendarEvent> openOutlook;
    private readonly Func<string?> pauseStatus;
    private readonly Action<TimeSpan?> pause;
    private readonly Action resume;
    private readonly Func<string> clockFormat;
    private readonly Func<bool> privacyMode;
    private readonly Func<string> clickAction;
    private readonly Action exit;
    private readonly Func<TrayFlyoutBounds?> pinnedBounds;
    private readonly Action<TrayFlyoutBounds> savePinnedBounds;
    private TrayFlyoutWindow? flyout;
    private readonly TrayHoverPolicy hoverPolicy = new(
        TimeSpan.FromMilliseconds(700),
        TimeSpan.FromMilliseconds(500));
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
        Action<CalendarEvent> openOutlook,
        Func<string?> pauseStatus,
        Action<TimeSpan?> pause,
        Action resume,
        Func<string> clockFormat,
        Func<bool> privacyMode,
        Func<string> clickAction,
        Func<TrayFlyoutBounds?> pinnedBounds,
        Action<TrayFlyoutBounds> savePinnedBounds,
        Action exit)
    {
        this.showSettings = showSettings;
        this.refresh = refresh;
        this.signIn = signIn;
        this.events = events;
        this.preview = preview;
        this.openOutlook = openOutlook;
        this.pauseStatus = pauseStatus;
        this.pause = pause;
        this.resume = resume;
        this.clockFormat = clockFormat;
        this.privacyMode = privacyMode;
        this.clickAction = clickAction;
        this.pinnedBounds = pinnedBounds;
        this.savePinnedBounds = savePinnedBounds;
        this.exit = exit;
        applicationIcon = Environment.ProcessPath is { } processPath
            ? Icon.ExtractAssociatedIcon(processPath)
            : null;
        pausedIcon = AppIconProvider.PausedTrayIcon;
        menu.Opening += (_, _) =>
        {
            DismissFlyoutAfterAction();
            BuildMenu();
        };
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
            var action = args.Button == MouseButtons.Left
                ? clickAction()
                : null;
            if (args.Button == MouseButtons.Right)
            {
                DismissFlyoutAfterAction();
            }
            else if (!TrayClickPolicy.ShowsFlyout(action))
            {
                HideFlyout();
            }
            if (args.Button != MouseButtons.Left) return;
            if (TrayClickPolicy.ShowsFlyout(action))
            {
                OpenFlyoutImmediately(Cursor.Position);
                return;
            }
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
        menu.Items.Add("Show upcoming meetings", null, (_, _) =>
        {
            menu.Close();
            OpenFlyoutImmediately(Cursor.Position);
        });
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
        var radius = HoverRadius();
        var cursorBounds = new Rectangle(
            cursor.X - radius,
            cursor.Y - radius,
            radius * 2,
            radius * 2);
        if (flyout is not null)
        {
            iconHoverBounds = Rectangle.Union(iconHoverBounds, cursorBounds);
            return;
        }

        if (iconHoverBounds.IsEmpty)
        {
            iconHoverBounds = cursorBounds;
            hoverPolicy.Reset();
        }
        else
        {
            iconHoverBounds = Rectangle.Union(iconHoverBounds, cursorBounds);
        }
        if (!hoverTimer.IsEnabled)
        {
            hoverTimer.Start();
        }
    }

    private void PollHover()
    {
        var cursor = Cursor.Position;
        if (flyout is null)
        {
            if (!hoverPolicy.ShouldOpen(iconHoverBounds.Contains(cursor), DateTimeOffset.UtcNow))
            {
                if (!iconHoverBounds.Contains(cursor))
                {
                    CancelPendingFlyout();
                }
                return;
            }

            OpenFlyoutImmediately(cursor);
            return;
        }

        if (!hoverPolicy.ShouldClose(
                iconHoverBounds.Contains(cursor),
                flyout.ContainsScreenPoint(cursor),
                DateTimeOffset.UtcNow,
                flyout.IsPinned))
        {
            return;
        }
        HideFlyout();
    }

    private static int HoverRadius() =>
        Math.Max(16, SystemInformation.SmallIconSize.Width);

    public void RefreshFlyout()
    {
        if (flyout is null)
        {
            return;
        }
        var calendar = events();
        flyout.Refresh(
            calendar.HasCalendarData,
            calendar.Events,
            privacyMode(),
            clockFormat());
    }

    private void OpenFlyoutImmediately(System.Drawing.Point position)
    {
        if (flyout is not null)
        {
            RefreshFlyout();
            flyout.Activate();
            return;
        }
        var calendar = events();
        var window = new TrayFlyoutWindow(
            SelectFlyoutMeeting,
            OpenFlyoutOutlook,
            ShowFlyoutContextMenu,
            HideFlyout,
            pinnedBounds,
            savePinnedBounds);
        flyout = window;
        window.ShowAt(
            position,
            HoverRadius(),
            calendar.HasCalendarData,
            calendar.Events,
            privacyMode(),
            clockFormat());
        hoverPolicy.Reset();
        hoverTimer.Start();
    }

    private void CancelPendingFlyout()
    {
        hoverTimer.Stop();
        hoverPolicy.Reset();
        iconHoverBounds = Rectangle.Empty;
    }

    private void SelectFlyoutMeeting(CalendarEvent meeting)
    {
        DismissFlyoutAfterAction();
        preview(meeting);
    }

    private void OpenFlyoutOutlook(CalendarEvent meeting)
    {
        DismissFlyoutAfterAction();
        openOutlook(meeting);
    }

    private void ShowFlyoutContextMenu(System.Drawing.Point position)
    {
        DismissFlyoutAfterAction();
        menu.Show(position);
    }

    private void HideFlyout()
    {
        hoverTimer.Stop();
        hoverPolicy.Reset();
        flyout?.Close();
        flyout = null;
        iconHoverBounds = Rectangle.Empty;
    }

    private void DismissFlyoutAfterAction()
    {
        if (TrayHoverPolicy.ShouldDismissAfterAction(flyout?.IsPinned == true))
        {
            HideFlyout();
        }
    }

    public void Dispose()
    {
        hoverTimer.Stop();
        icon.Visible = false;
        icon.Dispose();
        applicationIcon?.Dispose();
        pausedIcon?.Dispose();
        flyout?.Close();
        menu.Dispose();
    }
}
