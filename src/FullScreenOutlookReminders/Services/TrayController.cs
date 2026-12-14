using System.Drawing;
using System.Windows.Forms;

namespace FullScreenOutlookReminders.Services;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon icon;

    public TrayController(
        Action showSettings,
        Action refresh,
        Action signIn,
        Action demo,
        Action exit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open settings", null, (_, _) => showSettings());
        menu.Items.Add("Refresh calendar", null, (_, _) => refresh());
        menu.Items.Add("Sign in or retry", null, (_, _) => signIn());
        menu.Items.Add("Show demo reminder", null, (_, _) => demo());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());
        icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Outlook reminders",
            ContextMenuStrip = menu,
            Visible = true,
        };
        icon.MouseClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left) showSettings();
        };
    }

    public Icon Icon
    {
        set => icon.Icon = value;
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
