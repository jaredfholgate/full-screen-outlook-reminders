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
    private Mutex? singleInstance;
    private EventWaitHandle? showSignal;
    private WindowsStartupRegistration? startup;
    private CalendarReminderCoordinator? coordinator;
    private UpdateCoordinator? updates;
    private TrayController? tray;
    private MainWindow? settingsWindow;
    private readonly ReminderWindowQueue reminders = new();
    private ReminderDisplayGroup? activeReminder;
    private bool exiting;

    internal bool IsExiting => exiting;
    internal bool HasActiveReminder => activeReminder is not null;

    internal void ShowDemoFromWindow() => ShowDemo([]);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--apply-update", StringComparer.OrdinalIgnoreCase))
        {
            Shutdown(await WindowsUpdateInstaller.ApplyAsync(e.Args));
            return;
        }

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
        updates = new UpdateCoordinator(dataPath);
        updates.TryCleanStaging();

        startup = new WindowsStartupRegistration(Environment.ProcessPath);

        await coordinator.InitializeAsync();
        try
        {
            startup.SetEnabled(coordinator.Settings.StartWithWindows);
        }
        catch (Exception ex)
        {
            coordinator.ReportStartupError(ex.Message);
        }
        settingsWindow = new MainWindow(coordinator, startup, updates);
        tray = new TrayController(
            ShowSettings,
            () => _ = coordinator.RefreshAsync(),
            () => _ = coordinator.SignInAsync(),
            () => ShowDemo([]),
            () =>
            {
                ShowSettings();
                _ = updates.CheckAsync();
            },
            () => (coordinator.HasCalendarData, coordinator.GetUpcomingEvents()),
            PreviewReminder,
            ExitApplication);

        ThreadPool.RegisterWaitForSingleObject(
            showSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowSettings),
            state: null,
            millisecondsTimeOutInterval: -1,
            executeOnlyOnce: false);

        if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase))
            ShowSettings();
        if (coordinator.Settings.AutomaticUpdateChecks)
            _ = updates.CheckAsync();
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
        if (!reminders.TryEnqueue(calendarEvent)) return;
        ShowNextReminder();
    }

    private void ShowNextReminder()
    {
        if (!reminders.TryActivateNext(out var calendarEvent) || calendarEvent is null) return;
        var group = new ReminderDisplayGroup(
            calendarEvent,
            coordinator?.Settings.ShowOnAllScreens ?? true);
        activeReminder = group;
        group.JoinRequested += () => OpenJoinLink(calendarEvent);
        group.SnoozeRequested += requested => coordinator?.Snooze(requested);
        group.Closed += () =>
        {
            activeReminder = null;
            reminders.CompleteActive();
            group.Dispose();
            ShowNextReminder();
        };
    }

    internal void PreviewReminder(CalendarEvent calendarEvent)
    {
        if (activeReminder?.IsFor(calendarEvent) == true)
        {
            activeReminder.Activate();
            return;
        }
        QueueReminder(calendarEvent);
    }

    internal async Task<bool> InstallAvailableUpdateAsync()
    {
        if (updates is null) return false;
        if (activeReminder is not null)
        {
            System.Windows.MessageBox.Show(
                "Dismiss or snooze the current reminder before installing an update.",
                "Outlook reminders",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }
        if (!await updates.InstallAvailableAsync()) return false;
        ExitApplication();
        return true;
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
        if (coordinator is not null)
        {
            PreviewReminder(demo);
            return;
        }
        var group = new ReminderDisplayGroup(
            demo,
            showOnAllScreens: true,
            autoDismiss > 0 ? TimeSpan.FromSeconds(autoDismiss) : null);
        group.JoinRequested += () => OpenJoinLink(demo);
        group.Closed += () =>
        {
            group.Dispose();
            Shutdown();
        };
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
        activeReminder?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        exiting = true;
        tray?.Dispose();
        updates?.Dispose();
        coordinator?.Dispose();
        activeReminder?.Dispose();
        showSignal?.Dispose();
        singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static void OpenJoinLink(CalendarEvent calendarEvent)
    {
        if (!JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl)) return;
        Process.Start(new ProcessStartInfo(calendarEvent.JoinUrl!)
        {
            UseShellExecute = true,
        });
    }
}
