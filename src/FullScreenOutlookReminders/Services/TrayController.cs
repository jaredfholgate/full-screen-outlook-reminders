using System.Drawing;
using System.Windows.Forms;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly Icon? applicationIcon;
    private readonly ContextMenuStrip menu = new();
    private readonly Action showSettings;
    private readonly Action refresh;
    private readonly Action signIn;
    private readonly Action demo;
    private readonly Action checkUpdates;
    private readonly Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> upcoming;
    private readonly Action<CalendarEvent> preview;
    private readonly Action exit;

    public TrayController(
        Action showSettings,
        Action refresh,
        Action signIn,
        Action demo,
        Action checkUpdates,
        Func<(bool HasCalendarData, IReadOnlyList<CalendarEvent> Events)> upcoming,
        Action<CalendarEvent> preview,
        Action exit)
    {
        this.showSettings = showSettings;
        this.refresh = refresh;
        this.signIn = signIn;
        this.demo = demo;
        this.checkUpdates = checkUpdates;
        this.upcoming = upcoming;
        this.preview = preview;
        this.exit = exit;
        applicationIcon = Environment.ProcessPath is { } processPath
            ? Icon.ExtractAssociatedIcon(processPath)
            : null;
        menu.Opening += (_, _) => BuildMenu();
        BuildMenu();
        icon = new NotifyIcon
        {
            Icon = applicationIcon ?? SystemIcons.Application,
            Text = "Outlook reminders",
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
                "Outlook reminders",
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
                var subject = meeting.Subject.Length <= 60
                    ? meeting.Subject
                    : meeting.Subject[..57] + "...";
                var label = $"{meeting.Start.ToLocalTime():ddd h:mm tt}  {subject}";
                menu.Items.Add(label, null, (_, _) => preview(meeting));
            }
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open settings", null, (_, _) => showSettings());
        menu.Items.Add("Refresh calendar", null, (_, _) => refresh());
        menu.Items.Add("Sign in or retry", null, (_, _) => signIn());
        menu.Items.Add("Check for updates", null, (_, _) => checkUpdates());
        menu.Items.Add("Show demo reminder", null, (_, _) => demo());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        applicationIcon?.Dispose();
        menu.Dispose();
    }
}
