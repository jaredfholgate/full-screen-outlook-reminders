using System.Drawing;
using System.Windows.Forms;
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
    private readonly Action demo;
    private readonly Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> upcoming;
    private readonly Action<CalendarEvent> preview;
    private readonly Func<string?> pauseStatus;
    private readonly Action<TimeSpan?> pause;
    private readonly Action resume;
    private readonly Func<string> clockFormat;
    private readonly Func<bool> privacyMode;
    private readonly Action exit;

    public TrayController(
        Action showSettings,
        Action refresh,
        Action signIn,
        Action demo,
        Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> upcoming,
        Action<CalendarEvent> preview,
        Func<string?> pauseStatus,
        Action<TimeSpan?> pause,
        Action resume,
        Func<string> clockFormat,
        Func<bool> privacyMode,
        Action exit)
    {
        this.showSettings = showSettings;
        this.refresh = refresh;
        this.signIn = signIn;
        this.demo = demo;
        this.upcoming = upcoming;
        this.preview = preview;
        this.pauseStatus = pauseStatus;
        this.pause = pause;
        this.resume = resume;
        this.clockFormat = clockFormat;
        this.privacyMode = privacyMode;
        this.exit = exit;
        applicationIcon = Environment.ProcessPath is { } processPath
            ? Icon.ExtractAssociatedIcon(processPath)
            : null;
        pausedIcon = AppIconProvider.PausedTrayIcon;
        menu.Opening += (_, _) => BuildMenu();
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
            if (args.Button != MouseButtons.Left) return;
            var calendar = upcoming();
            if (calendar.HasCalendarData && calendar.Events.Count > 0)
            {
                preview(calendar.Events[0]);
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
    }

    private void BuildMenu()
    {
        menu.Items.Clear();
        var calendar = upcoming();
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
                var label = MeetingPrivacy.TrayLabel(
                    meeting,
                    privacyMode(),
                    clockFormat());
                menu.Items.Add(label, null, (_, _) => preview(meeting));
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
        menu.Items.Add("Show demo reminder", null, (_, _) => demo());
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

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        applicationIcon?.Dispose();
        pausedIcon?.Dispose();
        menu.Dispose();
    }
}
