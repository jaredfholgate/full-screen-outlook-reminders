using System.Windows.Threading;
using FullScreenOutlookReminders.Core;
using Microsoft.Win32;

namespace FullScreenOutlookReminders.Services;

public sealed class CalendarReminderCoordinator : IDisposable
{
    private readonly SettingsStore settingsStore;
    private readonly ReminderMarkerStore markerStore;
    private readonly OwaTokenProvider tokens;
    private readonly OutlookCalendarClient calendar;
    private readonly SemaphoreSlim refreshLock = new(1, 1);
    private readonly DispatcherTimer refreshTimer = new()
    {
        Interval = TimeSpan.FromMinutes(5),
    };
    private readonly DispatcherTimer evaluationTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1),
    };
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<string, (CalendarEvent Event, DateTimeOffset WakeAt)> snoozed = new(
        StringComparer.Ordinal);
    private IReadOnlyList<CalendarEvent> events = [];
    private DateTimeOffset startedAt;
    private bool evaluating;
    private bool disposed;

    public CalendarReminderCoordinator(
        SettingsStore settingsStore,
        ReminderMarkerStore markerStore,
        OwaTokenProvider tokens,
        OutlookCalendarClient calendar,
        DateTimeOffset startedAt)
    {
        this.settingsStore = settingsStore;
        this.markerStore = markerStore;
        this.tokens = tokens;
        this.calendar = calendar;
        this.startedAt = startedAt;
        refreshTimer.Tick += async (_, _) => await RefreshAsync();
        evaluationTimer.Tick += async (_, _) => await EvaluateAsync();
        SystemEvents.PowerModeChanged += PowerModeChanged;
        SystemEvents.SessionSwitch += SessionSwitch;
    }

    public AppSettings Settings { get; private set; } = new();
    public bool HasCalendarData { get; private set; }
    public string Status { get; private set; } = "Starting...";
    public event Action<CalendarEvent>? ReminderReady;
    public event Action<string>? StatusChanged;

    public async Task InitializeAsync()
    {
        Settings = await settingsStore.LoadAsync();
        await markerStore.LoadAsync(DateTimeOffset.UtcNow);
        await tokens.InitializeAsync();
        refreshTimer.Start();
        evaluationTimer.Start();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (disposed || !await refreshLock.WaitAsync(0, cancellationToken)) return;
        try
        {
            ReportStatus("Connecting to Outlook...");
            var now = DateTimeOffset.UtcNow;
            events = await calendar.GetEventsAsync(
                now.AddMinutes(-5),
                now.AddDays(2),
                cancellationToken);
            HasCalendarData = true;
            ReportStatus($"Calendar synced {DateTime.Now:t}; {events.Count} events in view.");
            await EvaluateAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportStatus($"Calendar refresh failed: {ex.Message}");
        }
        finally
        {
            refreshLock.Release();
        }
    }

    public async Task SignInAsync()
    {
        try
        {
            await tokens.ShowForSignInAsync();
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            ReportStatus($"Sign-in failed: {ex.Message}");
        }
    }

    public async Task SwitchAccountAsync()
    {
        try
        {
            await tokens.SwitchAccountAsync();
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            ReportStatus($"Account switch failed: {ex.Message}");
        }
    }

    public async Task UpdateSettingsAsync(
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        var normalized = AppSettings.Normalize(settings);
        if (AppSettings.LeadTimeChanged(Settings, normalized))
        {
            await markerStore.ClearUpcomingAsync(DateTimeOffset.UtcNow, cancellationToken);
            snoozed.Clear();
        }
        Settings = normalized;
        await settingsStore.SaveAsync(Settings, cancellationToken);
        await EvaluateAsync(cancellationToken);
    }

    public IReadOnlyList<CalendarEvent> GetUpcomingEvents() =>
        UpcomingMeetingPolicy.GetUpcoming(
            events,
            DateTimeOffset.UtcNow,
            ignoreEventsWithoutMeetingLink: Settings.IgnoreEventsWithoutMeetingLink);

    public DateTimeOffset? Snooze(CalendarEvent calendarEvent)
    {
        var wakeAt = SnoozePolicy.GetNextWake(calendarEvent.Start, DateTimeOffset.UtcNow);
        if (wakeAt is not null)
            snoozed[ReminderPolicy.EventKey(calendarEvent)] = (calendarEvent, wakeAt.Value);
        return wakeAt;
    }

    public void ReportStartupError(string message) =>
        ReportStatus($"Windows startup could not be updated: {message}");

    private async Task EvaluateAsync(CancellationToken cancellationToken = default)
    {
        if (evaluating || disposed) return;
        evaluating = true;
        try
        {
            var now = DateTimeOffset.UtcNow;
            var due = ReminderPolicy.GetDue(
                events,
                now,
                TimeSpan.FromMinutes(Settings.LeadMinutes),
                markerStore.Current(now),
                Settings.IgnoreEventsWithoutMeetingLink);
            foreach (var calendarEvent in due)
            {
                await markerStore.MarkAsync(
                    ReminderPolicy.EventKey(calendarEvent),
                    calendarEvent.Start,
                    calendarEvent.End + TimeSpan.FromMinutes(5),
                    cancellationToken);
                await dispatcher.InvokeAsync(() => ReminderReady?.Invoke(calendarEvent));
            }
            foreach (var (key, value) in snoozed.ToArray())
            {
                var current = events.FirstOrDefault(calendarEvent =>
                    ReminderPolicy.EventKey(calendarEvent) == key);
                if (current is null ||
                    current.IsCancelled ||
                    string.Equals(current.ResponseStatus, "Declined", StringComparison.OrdinalIgnoreCase) ||
                    (Settings.IgnoreEventsWithoutMeetingLink &&
                     !JoinLinkSelector.IsWebUrl(current.JoinUrl)))
                {
                    snoozed.Remove(key);
                    continue;
                }
                if (now < value.WakeAt) continue;
                snoozed.Remove(key);
                await dispatcher.InvokeAsync(() => ReminderReady?.Invoke(current));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ReportStatus($"Reminder check failed: {ex.Message}");
        }
        finally
        {
            evaluating = false;
        }
    }

    private void ReportStatus(string message)
    {
        Status = message;
        dispatcher.InvokeAsync(() => StatusChanged?.Invoke(message));
    }

    private async void PowerModeChanged(object sender, PowerModeChangedEventArgs args)
    {
        if (args.Mode == PowerModes.Resume) await RefreshAsync();
    }

    private async void SessionSwitch(object sender, SessionSwitchEventArgs args)
    {
        if (args.Reason is SessionSwitchReason.SessionUnlock) await RefreshAsync();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        refreshTimer.Stop();
        evaluationTimer.Stop();
        SystemEvents.PowerModeChanged -= PowerModeChanged;
        SystemEvents.SessionSwitch -= SessionSwitch;
        refreshLock.Dispose();
        tokens.Dispose();
    }
}
