using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;
using Microsoft.Win32;

namespace FullScreenOutlookReminders;

public partial class App : System.Windows.Application
{
    private static readonly TimeSpan AutoUpgradeSafetyBuffer = TimeSpan.FromMinutes(5);
    private Mutex? singleInstance;
    private Mutex? supervisorInstance;
    private EventWaitHandle? showSignal;
    private WindowsStartupRegistration? startup;
    private CalendarReminderCoordinator? coordinator;
    private UpdateCoordinator? updates;
    private ReminderSoundPlayer? reminderSounds;
    private TrayController? tray;
    private MainWindow? settingsWindow;
    private readonly ReminderWindowQueue reminders = new();
    private readonly Dictionary<string, IReadOnlyList<CalendarEvent>> manualGroups =
        new(StringComparer.Ordinal);
    private readonly HashSet<string> soundPendingKeys = new(StringComparer.Ordinal);
    private ReminderDisplayGroup? activeReminder;
    private bool activeReminderIsManual;
    private DispatcherTimer? autoUpgradeRetry;
    private bool autoUpgradeInProgress;
    private bool exiting;
    private DiagnosticLog? diagnostics;
    private DiagnosticExitReason exitReason = DiagnosticExitReason.Unknown;
    private string? configuredDataPath;

    internal bool IsExiting => exiting;
    internal bool HasActiveReminder => activeReminder is not null;

    internal void ShowDemoFromWindow() => ShowDemo([]);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            InitializeDiagnostics(e.Args);
            await StartAsync(e);
        }
        catch (AppDataPathException)
        {
            HandleDataPathFailure();
        }
        catch (Exception ex)
        {
            HandleUnexpectedException(
                DiagnosticExceptionSource.Startup,
                ex,
                DiagnosticExitReason.StartupFailed);
        }
    }

    private async Task StartAsync(StartupEventArgs e)
    {
        ApplyTheme(ThemePolicy.System);

        if (e.Args.Contains("--supervisor", StringComparer.OrdinalIgnoreCase))
        {
            await RunSupervisorAsync();
            return;
        }

        if (e.Args.Contains("--settings-preview", StringComparer.OrdinalIgnoreCase))
        {
            ShowSettingsPreview(e.Args);
            return;
        }

        if (e.Args.Contains("--apply-update", StringComparer.OrdinalIgnoreCase))
        {
            var exitCode = await WindowsUpdateInstaller.ApplyAsync(e.Args);
            RequestShutdown(
                exitCode == 0
                    ? DiagnosticExitReason.UpdateApplySucceeded
                    : DiagnosticExitReason.UpdateApplyFailed,
                exitCode);
            return;
        }

        if (e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase))
        {
            ShowDemo(e.Args);
            return;
        }

        singleInstance = new Mutex(
            initiallyOwned: true,
            AppPaths.SingleInstanceName,
            out var ownsMutex);
        showSignal = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            AppPaths.SingleInstanceName + ".Show");
        if (!ownsMutex)
        {
            showSignal.Set();
            RequestShutdown(DiagnosticExitReason.SingleInstance);
            return;
        }

        var dataPath = configuredDataPath!;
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
        coordinator.ReminderReady += calendarEvent =>
            QueueReminder(calendarEvent, isManualPreview: false);
        updates = new UpdateCoordinator(dataPath);
        reminderSounds = new ReminderSoundPlayer(dataPath);
        updates.TryCleanStaging();

        startup = new WindowsStartupRegistration(Environment.ProcessPath);

        await coordinator.InitializeAsync();
        ApplyTheme(coordinator.Settings.Theme);
        try
        {
            startup.SetEnabled(coordinator.Settings.StartWithWindows);
        }
        catch (Exception ex)
        {
            coordinator.ReportStartupError(ex.Message);
        }
        settingsWindow = new MainWindow(coordinator, startup, updates, reminderSounds);
        var flyoutStateStore = new TrayFlyoutStateStore(
            Path.Combine(dataPath, "tray-flyout.json"));
        TrayFlyoutBounds? flyoutBounds = null;
        try
        {
            flyoutBounds = await flyoutStateStore.LoadAsync();
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            JsonException)
        {
            coordinator.ReportStatus(
                $"Saved tray flyout position could not be loaded: {ex.Message}");
        }
        SystemEvents.UserPreferenceChanged += ThemePreferenceChanged;
        tray = new TrayController(
            ShowSettings,
            () => _ = coordinator.RefreshAsync(),
            () => _ = coordinator.SignInAsync(),
            () => (coordinator.HasCalendarData, coordinator.GetTrayEvents()),
            calendarEvent => PreviewReminder(calendarEvent),
            calendarEvent => OpenOutlookLink(calendarEvent),
            () => coordinator.PauseStatus,
            duration => _ = PauseRemindersAsync(duration),
            () => _ = ResumeRemindersAsync(),
            () => coordinator.Settings.ClockFormat,
            () => coordinator.Settings.PrivacyMode,
            () => coordinator.Settings.TrayClickAction,
            () => flyoutBounds,
            bounds =>
            {
                flyoutBounds = bounds;
                _ = SaveFlyoutBoundsAsync(
                    flyoutStateStore,
                    bounds,
                    coordinator);
            },
            ExitApplication);
        coordinator.PauseStateChanged += RefreshPauseState;
        coordinator.SettingsChanged += RefreshTimeDisplays;
        coordinator.TrayEventsChanged += tray.RefreshFlyout;
        RefreshPauseState();

        ThreadPool.RegisterWaitForSingleObject(
            showSignal,
            (_, _) => Dispatcher.BeginInvoke(ShowSettings),
            state: null,
            millisecondsTimeOutInterval: -1,
            executeOnlyOnce: false);

        if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase))
            ShowSettings();
        if (coordinator.Settings.AutomaticUpdateChecks)
            _ = CheckForUpdatesAsync();
    }

    private static async Task SaveFlyoutBoundsAsync(
        TrayFlyoutStateStore store,
        TrayFlyoutBounds bounds,
        CalendarReminderCoordinator coordinator)
    {
        try
        {
            await store.SaveAsync(bounds);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            JsonException)
        {
            coordinator.ReportStatus(
                $"Tray flyout position could not be saved: {ex.Message}");
        }
    }

    private void ShowSettings()
    {
        if (settingsWindow is null) return;
        if (!settingsWindow.IsVisible) settingsWindow.Show();
        if (settingsWindow.WindowState == WindowState.Minimized) settingsWindow.WindowState = WindowState.Normal;
        settingsWindow.Activate();
    }

    private void QueueReminder(
        CalendarEvent calendarEvent,
        bool isManualPreview = true)
    {
        if (activeReminder?.IsFor(calendarEvent) == true) return;
        if (!reminders.TryEnqueue(calendarEvent, isManualPreview)) return;
        var key = ReminderPolicy.EventKey(calendarEvent);
        if (ReminderSoundPolicy.ShouldPlay(
                coordinator?.Settings.PlayReminderSound ?? true,
                isManualPreview))
        {
            soundPendingKeys.Add(key);
        }
        else if (isManualPreview)
        {
            soundPendingKeys.Remove(key);
        }
        ShowNextReminder();
    }

    private void ShowNextReminder()
    {
        var allowAutomatic = coordinator?.IsPaused != true;
        if (activeReminder is not null) return;
        while (reminders.TryActivateNext(
                   out var calendarEvent,
                   out var isManualPreview,
                   allowAutomatic) &&
               calendarEvent is not null)
        {
            if (!isManualPreview && calendarEvent.End <= DateTimeOffset.UtcNow)
            {
                reminders.CompleteActive();
                soundPendingKeys.Remove(ReminderPolicy.EventKey(calendarEvent));
                continue;
            }
            ShowReminder(calendarEvent, isManualPreview);
            return;
        }
    }

    private void ShowReminder(
        CalendarEvent calendarEvent,
        bool isManualPreview)
    {
        if (soundPendingKeys.Remove(ReminderPolicy.EventKey(calendarEvent)))
        {
            try
            {
                reminderSounds?.Play(coordinator?.Settings.ReminderSound);
            }
            catch (Exception ex)
            {
                coordinator?.ReportStatus($"Reminder sound could not be played: {ex.Message}");
            }
        }
        var group = new ReminderDisplayGroup(
            calendarEvent,
            coordinator?.Settings.ShowOnAllScreens ?? true,
            AppSettings.EffectiveSnoozeSeconds(coordinator?.Settings),
            group: manualGroups.Remove(
                ReminderPolicy.EventKey(calendarEvent),
                out var manual)
                ? manual
                : coordinator?.GetOverlappingEvents(calendarEvent),
            privacyMode: coordinator?.Settings.PrivacyMode ?? false,
            isPaused: coordinator?.IsPaused ?? false,
            clockFormat: coordinator?.Settings.ClockFormat,
            isManualPreview: isManualPreview);
        activeReminder = group;
        activeReminderIsManual = isManualPreview;
        if (ReminderClosePolicy.ShouldMarkShown(isManualPreview) &&
            coordinator is not null)
            _ = coordinator.MarkReminderShownAsync(calendarEvent);
        group.JoinRequested += OpenJoinLink;
        group.OpenOutlookRequested += OpenOutlookLink;
        group.SnoozeRequested += requested => coordinator?.Snooze(requested);
        group.PauseRequested += duration => _ = PauseRemindersAsync(duration);
        group.ResumeRequested += () => _ = ResumeRemindersAsync(group);
        group.Closed += () =>
        {
            activeReminder = null;
            activeReminderIsManual = false;
            reminders.CompleteActive();
            group.Dispose();
            ShowNextReminder();
        };
    }

    internal void PreviewReminder(
        CalendarEvent calendarEvent,
        IReadOnlyList<CalendarEvent>? group = null)
    {
        if (activeReminder?.IsFor(calendarEvent) == true)
        {
            activeReminder.Activate();
            return;
        }
        if (group is not null)
        {
            manualGroups[ReminderPolicy.EventKey(calendarEvent)] = group;
        }
        QueueReminder(calendarEvent);
    }

    internal async Task CheckForUpdatesAsync()
    {
        if (updates is null) return;
        await updates.CheckAsync();
        await TryAutoUpgradeAsync();
    }

    internal async Task UpdatePreferencesChangedAsync(
        bool automaticChecksWasEnabled,
        bool automaticUpgradesWasEnabled)
    {
        if (coordinator?.Settings.AutomaticUpgrades != true)
        {
            autoUpgradeRetry?.Stop();
            autoUpgradeRetry = null;
            return;
        }
        if (!automaticChecksWasEnabled ||
            !automaticUpgradesWasEnabled)
        {
            await CheckForUpdatesAsync();
            return;
        }
        await TryAutoUpgradeAsync();
    }

    internal async Task<bool> InstallAvailableUpdateAsync(bool automatic = false)
    {
        if (updates is null) return false;
        var deferred = AutoUpgradeDeferralReason();
        if (automatic && deferred is not null)
        {
            updates.ReportDeferred($"Automatic upgrade deferred: {deferred}.");
            ScheduleAutoUpgradeRetry();
            return false;
        }
        if (activeReminder is not null)
        {
            System.Windows.MessageBox.Show(
                "Dismiss or snooze the current reminder before installing an update.",
                "Into Focus",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }
        if (coordinator?.IsSignInWindowVisible == true)
        {
            System.Windows.MessageBox.Show(
                "Finish or cancel Outlook sign-in before installing an update.",
                "Into Focus",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }
        if (!await updates.InstallAvailableAsync()) return false;
        RequestShutdown(DiagnosticExitReason.UpdateRestart);
        return true;
    }

    private async Task TryAutoUpgradeAsync()
    {
        if (autoUpgradeInProgress ||
            coordinator?.Settings.AutomaticUpgrades != true ||
            updates?.Available is null)
        {
            return;
        }
        autoUpgradeRetry?.Stop();
        var deferred = AutoUpgradeDeferralReason();
        if (deferred is not null)
        {
            updates.ReportDeferred($"Automatic upgrade deferred: {deferred}.");
            ScheduleAutoUpgradeRetry();
            return;
        }
        autoUpgradeInProgress = true;
        try
        {
            await InstallAvailableUpdateAsync(automatic: true);
        }
        finally
        {
            autoUpgradeInProgress = false;
        }
    }

    private string? AutoUpgradeDeferralReason()
    {
        var hasCalendarData = coordinator?.HasCalendarData == true;
        var signInVisible = coordinator?.IsSignInWindowVisible == true;
        var imminent = hasCalendarData &&
            coordinator!.HasImminentReminder(
                AutoUpgradeSafetyBuffer,
                DateTimeOffset.UtcNow);
        if (UpdateSafetyPolicy.CanAutoInstall(
                activeReminder is not null,
                signInVisible,
                hasCalendarData,
                imminent))
        {
            return null;
        }
        if (activeReminder is not null) return "a reminder is open";
        if (signInVisible) return "Outlook sign-in is open";
        if (!hasCalendarData) return "calendar data is still loading";
        if (imminent)
            return "a reminder is due within five minutes";
        return null;
    }

    private void ScheduleAutoUpgradeRetry()
    {
        if (coordinator?.Settings.AutomaticUpgrades != true) return;
        autoUpgradeRetry ??= new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1),
        };
        if (autoUpgradeRetry.Tag is null)
        {
            autoUpgradeRetry.Tick += async (_, _) =>
            {
                autoUpgradeRetry?.Stop();
                await TryAutoUpgradeAsync();
            };
            autoUpgradeRetry.Tag = true;
        }
        autoUpgradeRetry.Start();
    }

    private void ShowDemo(IReadOnlyList<string> args)
    {
        if (string.Equals(
                ArgumentValue(args, "--preview-theme"),
                "Light",
                StringComparison.OrdinalIgnoreCase))
        {
            ApplyTheme(ThemePolicy.Light);
        }
        else if (string.Equals(
                     ArgumentValue(args, "--preview-theme"),
                     "Dark",
                     StringComparison.OrdinalIgnoreCase))
        {
            ApplyTheme(ThemePolicy.Dark);
        }
        var seconds = ArgumentInt(args, "--demo-seconds", 60);
        var autoDismiss = ArgumentInt(args, "--demo-auto-dismiss", 0);
        var start = DateTimeOffset.Now.AddSeconds(seconds);
        var demo = DemoEvent(
            "demo-main",
            "Demo meeting",
            start,
            start.AddMinutes(30),
            includeMeetingLink: !args.Contains(
                "--demo-no-link",
                StringComparer.OrdinalIgnoreCase) &&
                !args.Contains(
                    "--demo-no-item-link",
                    StringComparer.OrdinalIgnoreCase),
            includeOutlookLink: !args.Contains(
                "--demo-no-item-link",
                StringComparer.OrdinalIgnoreCase));
        var overlaps = new[]
        {
            demo,
            DemoEvent(
                "demo-design",
                "Design review",
                start.AddMinutes(-5),
                start.AddMinutes(20)),
            DemoEvent(
                "demo-planning",
                "Planning sync",
                start.AddMinutes(10),
                start.AddMinutes(40)),
            DemoEvent(
                "demo-customer",
                "Customer catch-up",
                start.AddMinutes(20),
                start.AddMinutes(50)),
        };
        if (coordinator is not null)
        {
            PreviewReminder(demo, overlaps);
            return;
        }
        var group = new ReminderDisplayGroup(
            demo,
            showOnAllScreens: true,
            autoDismiss: autoDismiss > 0 ? TimeSpan.FromSeconds(autoDismiss) : null,
            group: overlaps,
            privacyMode: args.Contains("--demo-privacy", StringComparer.OrdinalIgnoreCase) ||
                         (coordinator?.Settings.PrivacyMode ?? false),
            isPaused: args.Contains("--demo-paused", StringComparer.OrdinalIgnoreCase) ||
                      (coordinator?.IsPaused ?? false),
            isManualPreview: true);
        group.JoinRequested += OpenJoinLink;
        var probeOpenOutlook = args.Contains(
            "--demo-open-outlook-probe",
            StringComparer.OrdinalIgnoreCase);
        if (probeOpenOutlook)
        {
            group.OpenOutlookRequested += _ => true;
        }
        else
        {
            group.OpenOutlookRequested += OpenOutlookLink;
        }
        group.PauseRequested += _ => group.SetPaused(true);
        group.ResumeRequested += () => group.SetPaused(false);
        var probeResult = ArgumentValue(args, "--demo-probe-result");
        group.Closed += () =>
        {
            if (probeOpenOutlook && probeResult is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(probeResult)!);
                File.WriteAllText(probeResult, "All reminder windows closed after Outlook action.");
            }
            group.Dispose();
            RequestShutdown(DiagnosticExitReason.PreviewCompleted);
        };
        if (probeOpenOutlook)
        {
            var probe = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            probe.Tick += (_, _) =>
            {
                probe.Stop();
                group.RequestOpenOutlook();
            };
            probe.Start();
        }
    }

    private void ShowSettingsPreview(IReadOnlyList<string> args)
    {
        var dataPath = Path.Combine(
            Environment.CurrentDirectory,
            "artifacts",
            "visual-preview");
        var tokens = new OwaTokenProvider(Path.Combine(dataPath, "WebView2"));
        coordinator = new CalendarReminderCoordinator(
            new SettingsStore(Path.Combine(dataPath, "settings.json")),
            new ReminderMarkerStore(Path.Combine(dataPath, "markers.json")),
            tokens,
            new OutlookCalendarClient(tokens),
            DateTimeOffset.UtcNow);
        coordinator.SetPreviewSettings(new AppSettings
        {
            CalendarLookAheadHours = 48,
            UpcomingMeetingCount = 10,
            IncludedResponseStatuses = ["Accepted"],
            AutomaticUpdateChecks = true,
            ReminderSound = args.Contains(
                "--preview-custom-sound",
                StringComparer.OrdinalIgnoreCase)
                ? "Custom"
                : args.Contains(
                    "--preview-windows-calendar-sound",
                    StringComparer.OrdinalIgnoreCase)
                    ? "WindowsCalendarReminder"
                    : ReminderSoundPolicy.Default,
        });
        coordinator.ReportStatus("Synthetic visual preview.");
        coordinator.SetPreviewAccount(
            new OutlookAccountInfo("Alex Morgan", "alex.morgan@example.test"));
        var previewCalendars = new OutlookCalendarInfo[]
        {
            new("primary-calendar", "Calendar", true, "alex.morgan@example.test"),
            new(
                "shared-project-calendar",
                "Cross-functional project calendar for shared planning",
                false,
                "Alex Morgan"),
            new("team-calendar", "Team calendar", false, "Project team"),
        };
        coordinator.SetPreviewCalendars(previewCalendars);
        updates = new UpdateCoordinator(dataPath);
        reminderSounds = new ReminderSoundPlayer(dataPath);
        updates.SetPreviewState(new AvailableUpdate(
            new Version(1, 2, 3),
            "v1.2.3",
            new Uri(
                "https://github.com/jaredfholgate/into-focus/releases/tag/v1.2.3"),
            new Uri(
                "https://github.com/jaredfholgate/into-focus/releases/download/v1.2.3/IntoFocus.exe"),
            new Uri(
                "https://github.com/jaredfholgate/into-focus/releases/download/v1.2.3/THIRD-PARTY-NOTICES.txt"),
            new Uri(
                "https://github.com/jaredfholgate/into-focus/releases/download/v1.2.3/IntoFocus-win-x64.sha256")));
        startup = new WindowsStartupRegistration(Environment.ProcessPath);
        settingsWindow = new MainWindow(coordinator, startup, updates, reminderSounds);
        var previewHeight = ArgumentInt(args, "--settings-height", 0);
        if (previewHeight > 0) settingsWindow.Height = previewHeight;
        var theme = string.Equals(
            ArgumentValue(args, "--preview-theme"),
            "Light",
            StringComparison.OrdinalIgnoreCase)
            ? ThemePolicy.Light
            : ThemePolicy.Dark;
        ApplyTheme(theme);
        if (args.Contains("--preview-success", StringComparer.OrdinalIgnoreCase))
            settingsWindow.ShowPreviewValidation(true, "Settings saved.");
        settingsWindow.Show();
        if (args.Contains("--settings-scroll-bottom", StringComparer.OrdinalIgnoreCase))
        {
            settingsWindow.UpdateLayout();
            settingsWindow.ScrollSettingsToBottom();
        }
        else if (args.Contains("--settings-scroll-account", StringComparer.OrdinalIgnoreCase))
        {
            settingsWindow.UpdateLayout();
            settingsWindow.ScrollSettingsToAccount();
        }
        else if (args.Contains("--settings-scroll-sound", StringComparer.OrdinalIgnoreCase))
        {
            settingsWindow.UpdateLayout();
            settingsWindow.ScrollSettingsToSound();
        }
        else if (args.Contains("--settings-scroll-calendar", StringComparer.OrdinalIgnoreCase))
        {
            settingsWindow.UpdateLayout();
            settingsWindow.ScrollSettingsToCalendar();
        }
        if (ArgumentValue(args, "--settings-theme-probe-result") is { } probePath)
        {
            var probeStep = 0;
            var probePassed = true;
            var probe = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250),
            };
            probe.Tick += (_, _) =>
            {
                switch (probeStep++)
                {
                    case 0:
                        ApplyTheme(ThemePolicy.Dark);
                        break;
                    case 1:
                        ApplyTheme(ThemePolicy.Light);
                        break;
                    case 2:
                        ApplyTheme(ThemePolicy.Dark);
                        coordinator.SetPreviewCalendars([]);
                        break;
                    case 3:
                        ApplyTheme(ThemePolicy.Light);
                        coordinator.SetPreviewCalendars(previewCalendars);
                        break;
                    case 4:
                        ApplyTheme(ThemePolicy.System);
                        break;
                    default:
                        probe.Stop();
                        Directory.CreateDirectory(Path.GetDirectoryName(probePath)!);
                        File.WriteAllText(
                            probePath,
                            probePassed ? "PASS" : "FAIL");
                        RequestShutdown(
                            DiagnosticExitReason.PreviewCompleted,
                            probePassed ? 0 : 1);
                        return;
                }
                settingsWindow.UpdateLayout();
                probePassed &= settingsWindow.CalendarChoiceBrushesMatchTheme();
            };
            probe.Start();
        }
    }

    private static int ArgumentInt(IReadOnlyList<string> args, string name, int fallback)
    {
        var exact = args.FirstOrDefault(
            arg => arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        return int.TryParse(exact?[(name.Length + 1)..], out var value) ? Math.Max(0, value) : fallback;
    }

    private static string? ArgumentValue(
        IReadOnlyList<string> args,
        string name)
    {
        var exact = args.FirstOrDefault(
            arg => arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        return exact?[(name.Length + 1)..];
    }

    private void ExitApplication()
    {
        settingsWindow?.Close();
        activeReminder?.Dispose();
        RequestShutdown(DiagnosticExitReason.UserRequested);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        exiting = true;
        diagnostics?.WriteExit(exitReason, e.ApplicationExitCode);
        Dispatcher.UnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= AppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= UnobservedTaskException;
        SessionEnding -= ApplicationSessionEnding;
        tray?.Dispose();
        updates?.Dispose();
        reminderSounds?.Dispose();
        autoUpgradeRetry?.Stop();
        coordinator?.Dispose();
        activeReminder?.Dispose();
        showSignal?.Dispose();
        singleInstance?.Dispose();
        supervisorInstance?.Dispose();
        SystemEvents.UserPreferenceChanged -= ThemePreferenceChanged;
        base.OnExit(e);
    }

    private void InitializeDiagnostics(IReadOnlyList<string> args)
    {
        var targetExecutable = ArgumentValue(args, "--update-target") ??
            Environment.ProcessPath;
        configuredDataPath = AppPaths.PrepareDataDirectory(targetExecutable);
        var dataPath = configuredDataPath;
        diagnostics = new DiagnosticLog(Path.Combine(dataPath, "diagnostics.log"));
        Dispatcher.UnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += AppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += UnobservedTaskException;
        SessionEnding += ApplicationSessionEnding;
        var version = typeof(App).Assembly.GetName().Version?.ToString() ?? "unknown";
        var mode = args.Contains("--apply-update", StringComparer.OrdinalIgnoreCase)
            ? DiagnosticLaunchMode.ApplyUpdate
            : args.Contains("--supervisor", StringComparer.OrdinalIgnoreCase)
                ? DiagnosticLaunchMode.Supervisor
            : args.Contains("--settings-preview", StringComparer.OrdinalIgnoreCase)
                ? DiagnosticLaunchMode.SettingsPreview
                : args.Contains("--demo", StringComparer.OrdinalIgnoreCase)
                    ? DiagnosticLaunchMode.Demo
                    : args.Contains("--background", StringComparer.OrdinalIgnoreCase)
                        ? DiagnosticLaunchMode.Background
                        : DiagnosticLaunchMode.Normal;
        diagnostics.WriteStartup(
            version,
            Environment.ProcessId,
            Process.GetCurrentProcess().SessionId,
            mode);
    }

    private async Task PauseRemindersAsync(TimeSpan? duration)
    {
        if (coordinator is null || exiting) return;
        try
        {
            await coordinator.PauseAsync(duration);
        }
        catch (Exception ex) when (IsSettingsPersistenceFailure(ex))
        {
            ReportSettingsPersistenceFailure("pause", ex);
        }
    }

    private async Task ResumeRemindersAsync(ReminderDisplayGroup? group = null)
    {
        if (coordinator is null || exiting) return;
        try
        {
            await coordinator.ResumeAsync();
            group?.SetPaused(false);
        }
        catch (Exception ex) when (IsSettingsPersistenceFailure(ex))
        {
            ReportSettingsPersistenceFailure("resume", ex);
        }
    }

    private static bool IsSettingsPersistenceFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            System.Text.Json.JsonException or
            NotSupportedException;

    private void ReportSettingsPersistenceFailure(
        string action,
        Exception exception)
    {
        diagnostics?.WriteException(
            DiagnosticExceptionSource.SettingsPersistence,
            exception);
        var message =
            $"Into Focus could not {action} reminders. The previous settings remain active.";
        coordinator?.ReportStatus(message);
        System.Windows.MessageBox.Show(
            $"{message} Check that the configured data folder is writable and try again.",
            "Into Focus",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void HandleDataPathFailure()
    {
        if (exiting) return;
        System.Windows.MessageBox.Show(
            $"Into Focus cannot use its configured data folder. Check {AppPaths.DataLocationFile} next to IntoFocus.exe; the folder must be an accessible absolute path.",
            "Into Focus data folder",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        RequestShutdown(DiagnosticExitReason.StartupFailed, 1);
    }

    private void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        var logged = diagnostics?.WriteException(
            DiagnosticExceptionSource.Dispatcher,
            e.Exception) == true;
        e.Handled = true;
        ReportUnexpectedFailure(
            DiagnosticExceptionSource.Dispatcher,
            diagnosticWritten: logged);
    }

    private void AppDomainUnhandledException(
        object sender,
        UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            diagnostics?.WriteException(
                DiagnosticExceptionSource.AppDomain,
                exception);
        }
        exitReason = DiagnosticExitReason.UnexpectedFailure;
    }

    private void UnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        diagnostics?.WriteException(
            DiagnosticExceptionSource.UnobservedTask,
            e.Exception);
        e.SetObserved();
    }

    private void ApplicationSessionEnding(
        object sender,
        SessionEndingCancelEventArgs e)
    {
        exitReason = DiagnosticExitReason.SessionEnding;
        diagnostics?.WriteSessionEnding(e.ReasonSessionEnding.ToString());
    }

    private void HandleUnexpectedException(
        DiagnosticExceptionSource source,
        Exception exception,
        DiagnosticExitReason reason)
    {
        var logged = diagnostics?.WriteException(source, exception) == true;
        ReportUnexpectedFailure(source, reason, logged);
    }

    private void ReportUnexpectedFailure(
        DiagnosticExceptionSource source,
        DiagnosticExitReason reason = DiagnosticExitReason.UnexpectedFailure,
        bool diagnosticWritten = false)
    {
        if (exiting) return;
        try
        {
            var diagnostic = diagnosticWritten
                ? "A privacy-safe diagnostic was written to diagnostics.log."
                : "Diagnostic logging was unavailable.";
            System.Windows.MessageBox.Show(
                $"Into Focus encountered an unexpected {source.ToString().ToLowerInvariant()} error and will close. {diagnostic}",
                "Into Focus",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            RequestShutdown(reason, 1);
        }
    }

    private void RequestShutdown(
        DiagnosticExitReason reason,
        int exitCode = 0)
    {
        if (exiting) return;
        exiting = true;
        exitReason = reason;
        Shutdown(ProcessRecoveryPolicy.ExitCode(reason, exitCode));
    }

    private async Task RunSupervisorAsync()
    {
        supervisorInstance = new Mutex(
            initiallyOwned: true,
            AppPaths.SupervisorInstanceName,
            out var ownsMutex);
        if (!ownsMutex)
        {
            diagnostics?.WriteSupervisor("already-running");
            RequestShutdown(DiagnosticExitReason.SingleInstance);
            return;
        }
        var processPath = Environment.ProcessPath
            ?? throw new InvalidOperationException(
                "The supervisor executable path is unavailable.");
        var code = await new SupervisorService(
            processPath,
            diagnostics!).RunAsync(CancellationToken.None);
        RequestShutdown(
            DiagnosticExitReason.SupervisorComplete,
            code);
    }

    private static bool OpenJoinLink(CalendarEvent calendarEvent)
    {
        if (!JoinLinkSelector.IsWebUrl(calendarEvent.JoinUrl))
        {
            ShowExternalLinkFailure(
                "The meeting link is not a valid secure web address.");
            return false;
        }
        return ExternalLinkLauncher.TryOpen(
            calendarEvent.JoinUrl!,
            "meeting link",
            ShowExternalLinkFailure);
    }

    private static CalendarEvent DemoEvent(
        string id,
        string subject,
        DateTimeOffset start,
        DateTimeOffset end,
        bool includeMeetingLink = true,
        bool includeOutlookLink = true) =>
        new(
            id,
            subject,
            start,
            end,
            false,
            false,
            "Accepted",
            "Microsoft Teams",
            "Outlook reminder demo",
            includeMeetingLink ? "https://teams.microsoft.com/" : null,
            includeOutlookLink
                ? M365Origins.CalendarItemUrl(
                    null,
                    id,
                    "https://outlook.office.com")
                : null);

    private static bool OpenOutlookLink(CalendarEvent calendarEvent)
    {
        if (!M365Origins.IsOutlookWebLink(calendarEvent.OutlookWebLink))
        {
            ShowExternalLinkFailure(
                "Outlook did not provide a safe link to this calendar item.");
            return false;
        }
        return ExternalLinkLauncher.TryOpen(
            calendarEvent.OutlookWebLink!,
            "Outlook calendar item",
            ShowExternalLinkFailure);
    }

    private static void ShowExternalLinkFailure(string message)
    {
        var owner = System.Windows.Application.Current.Windows
            .OfType<Window>()
            .FirstOrDefault(window => window.IsVisible && window.IsActive);
        if (owner is null)
        {
            System.Windows.MessageBox.Show(
                message,
                "Into Focus",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }
        System.Windows.MessageBox.Show(
            owner,
            message,
            "Into Focus",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    internal void ApplyTheme(string? theme) =>
        ThemeManager.Apply(Resources, theme);

    private void ThemePreferenceChanged(object? sender, UserPreferenceChangedEventArgs args)
    {
        if (coordinator is not null &&
            ThemePolicy.Normalize(coordinator.Settings.Theme) == ThemePolicy.System)
        {
            Dispatcher.InvokeAsync(() => ApplyTheme(ThemePolicy.System));
        }
    }

    private void RefreshPauseState()
    {
        var paused = coordinator?.PauseStatus;
        tray?.UpdatePauseState(paused);
        if (settingsWindow is not null)
            settingsWindow.Icon = paused is null
                ? AppIconProvider.NormalWindowIcon
                : AppIconProvider.PausedWindowIcon;
        activeReminder?.SetPaused(paused is not null);
        if (paused is not null && activeReminder is not null && !activeReminderIsManual)
            activeReminder.Dismiss();
    }

    private void RefreshTimeDisplays() =>
        activeReminder?.SetClockFormat(
            coordinator?.Settings.ClockFormat);

}
