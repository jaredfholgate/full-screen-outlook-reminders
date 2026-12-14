using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceName = @"Local\FullScreenOutlookReminders";
    private readonly CancellationTokenSource shutdown = new();
    private Mutex? singleInstance;
    private EventWaitHandle? showSignal;
    private WindowsStartupRegistration? startup;
    private CalendarReminderCoordinator? coordinator;
    private TrayController? tray;
    private MainWindow? settingsWindow;
    private readonly Queue<CalendarEvent> reminders = [];
    private ReminderWindow? activeReminder;
    private bool exiting;

    internal bool IsExiting => exiting;

    internal void ShowDemoFromWindow() => ShowDemo([]);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase))
        {
            ShowDemo(e.Args);
            return;
        }

        singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out var ownsMutex);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstanceName + ".Show");
        if (!ownsMutex)
        {
            showSignal.Set();
            Shutdown();
            return;
        }

        var dataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FullScreenOutlookReminders");
        var settingsStore = new SettingsStore(Path.Combine(dataPath, "settings.json"));
        var markerStore = new ReminderMarkerStore(Path.Combine(dataPath, "reminder-markers.json"));
        var tokens = new OwaTokenProvider(Path.Combine(dataPath, "WebView2"));
        var calendar = new OutlookCalendarClient(tokens);
        coordinator = new CalendarReminderCoordinator(
            settingsStore,
            markerStore,
            tokens,
            calendar,
            DateTimeOffset.UtcNow);
        coordinator.ReminderReady += QueueReminder;

        startup = new WindowsStartupRegistration(Environment.ProcessPath);
        tray = new TrayController(
            ShowSettings,
            () => _ = coordinator.RefreshAsync(),
            () => _ = coordinator.SignInAsync(),
            () => ShowDemo([]),
            ExitApplication);
        tray.Icon = System.Drawing.SystemIcons.Application;

        await coordinator.InitializeAsync();
        try
        {
            startup.SetEnabled(coordinator.Settings.StartWithWindows);
        }
        catch (Exception ex)
        {
            coordinator.ReportStartupError(ex.Message);
        }
        settingsWindow = new MainWindow(coordinator, startup);

        ThreadPool.RegisterWaitForSingleObject(
            showSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowSettings),
            state: null,
            millisecondsTimeOutInterval: -1,
            executeOnlyOnce: false);

        if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase))
            ShowSettings();
    }

    private void ShowSettings()
    {
        if (settingsWindow is null) return;
        if (!settingsWindow.IsVisible) settingsWindow.Show();
        if (settingsWindow.WindowState == WindowState.Minimized) settingsWindow.WindowState = WindowState.Normal;
        settingsWindow.Activate();
    }

    private void QueueReminder(CalendarEvent calendarEvent)
    {
        reminders.Enqueue(calendarEvent);
        ShowNextReminder();
    }

    private void ShowNextReminder()
    {
        if (activeReminder is not null || reminders.Count == 0) return;
        var calendarEvent = reminders.Dequeue();
        activeReminder = new ReminderWindow(calendarEvent);
        activeReminder.Closed += (_, _) =>
        {
            activeReminder = null;
            ShowNextReminder();
        };
        activeReminder.Show();
    }

    private void ShowDemo(IReadOnlyList<string> args)
    {
        var seconds = ArgumentInt(args, "--demo-seconds", 60);
        var autoDismiss = ArgumentInt(args, "--demo-auto-dismiss", 0);
        var demo = new CalendarEvent(
            "demo",
            "Demo meeting",
            DateTimeOffset.Now.AddSeconds(seconds),
            DateTimeOffset.Now.AddSeconds(seconds + 30 * 60),
            IsAllDay: false,
            IsCancelled: false,
            ResponseStatus: "Accepted",
            Location: "Microsoft Teams",
            Organizer: "Outlook reminder demo",
            JoinUrl: "https://teams.microsoft.com/");
        var window = new ReminderWindow(demo, autoDismiss > 0 ? TimeSpan.FromSeconds(autoDismiss) : null);
        window.Closed += (_, _) =>
        {
            if (coordinator is null && activeReminder is null) Shutdown();
        };
        window.Show();
    }

    private static int ArgumentInt(IReadOnlyList<string> args, string name, int fallback)
    {
        var exact = args.FirstOrDefault(
            arg => arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        return int.TryParse(exact?[(name.Length + 1)..], out var value) ? Math.Max(0, value) : fallback;
    }

    private void ExitApplication()
    {
        exiting = true;
        settingsWindow?.Close();
        activeReminder?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        exiting = true;
        shutdown.Cancel();
        tray?.Dispose();
        coordinator?.Dispose();
        showSignal?.Dispose();
        singleInstance?.Dispose();
        shutdown.Dispose();
        base.OnExit(e);
    }
}
