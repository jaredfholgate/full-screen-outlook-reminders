using System.Windows.Threading;
using System.Net.Http;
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
    private readonly AsyncOperationLifetime refreshLifetime = new();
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
        tokens.IdentityInvalidated += ClearAccount;
    }

    public AppSettings Settings { get; private set; } = new();
    public bool HasCalendarData { get; private set; }
    public IReadOnlyList<OutlookCalendarInfo> AvailableCalendars { get; private set; } = [];
    public OutlookAccountInfo? Account { get; private set; }
    public string AccountStatus { get; private set; } = "Connecting to Outlook...";
    public string Status { get; private set; } = "Starting...";
    public event Action<CalendarEvent>? ReminderReady;
    public event Action<string>? StatusChanged;
    public event Action<IReadOnlyList<OutlookCalendarInfo>>? CalendarsChanged;
    public event Action? AccountChanged;
    public event Action? PauseStateChanged;
    public event Action? SettingsChanged;
    public event Action? TrayEventsChanged;
    public bool IsPaused => PausePolicy.IsPaused(Settings, DateTimeOffset.UtcNow);
    public bool IsSignInWindowVisible => tokens.IsSignInWindowVisible;
    public string? PauseStatus => PausePolicy.Status(
        Settings,
        DateTimeOffset.UtcNow,
        Settings.ClockFormat);
    private DateTimeOffset? lastCalendarSync;
    private int lastCalendarEventCount;
    private string lastCalendarSyncWarning = string.Empty;

    internal void SetPreviewSettings(AppSettings settings) =>
        Settings = AppSettings.Normalize(settings);

    internal void SetPreviewAccount(OutlookAccountInfo account) =>
        SetAccount(account);

    internal void SetPreviewCalendars(
        IReadOnlyList<OutlookCalendarInfo> calendars)
    {
        AvailableCalendars = calendars;
        CalendarsChanged?.Invoke(calendars);
    }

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
        if (!refreshLifetime.TryEnter()) return;
        using var linkedCancellation = CancellationTokenSource
            .CreateLinkedTokenSource(
                cancellationToken,
                refreshLifetime.CancellationToken);
        var effectiveCancellation = linkedCancellation.Token;
        var acquired = false;
        try
        {
            if (!await refreshLock.WaitAsync(0, effectiveCancellation)) return;
            acquired = true;
            ReportStatus("Connecting to Outlook...");
            var now = DateTimeOffset.UtcNow;
            string? catalogWarning = null;
            try
            {
                SetAccount(await calendar.GetAccountAsync(effectiveCancellation));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                SetAccount(null, "Signed-in account details are unavailable.");
            }
            try
            {
                AvailableCalendars =
                    await calendar.GetCalendarsAsync(effectiveCancellation);
                _ = Dispatcher.CurrentDispatcher.InvokeAsync(
                    () => CalendarsChanged?.Invoke(AvailableCalendars));
            }
            catch (HttpRequestException)
            {
                AvailableCalendars = [];
                catalogWarning = "Calendar choices could not be loaded.";
            }
            var fetch = await calendar.GetEventsAsync(
                now.AddMinutes(-5),
                AppSettings.CalendarLookAheadEnd(now, Settings),
                AvailableCalendars,
                Settings.SelectedCalendarIds ?? [],
                effectiveCancellation);
            events = fetch.Events;
            HasCalendarData = true;
            var selectedMissing = (Settings.SelectedCalendarIds ?? [])
                .Where(id => AvailableCalendars.Count > 0 &&
                             AvailableCalendars.All(calendar =>
                                 !calendar.Id.Equals(id, StringComparison.Ordinal)))
                .ToArray();
            var warning = string.Join(
                " ",
                new[]
                {
                    catalogWarning,
                    fetch.FailedCalendars.Count > 0
                        ? $"Could not sync: {string.Join(", ", fetch.FailedCalendars)}."
                        : null,
                    selectedMissing.Length > 0
                        ? "Some selected calendars are no longer available."
                        : null,
                }.Where(value => !string.IsNullOrWhiteSpace(value)));
            lastCalendarSync = DateTimeOffset.Now;
            lastCalendarEventCount = events.Count;
            lastCalendarSyncWarning = warning;
            ReportStatus(CalendarSyncStatus());
            await EvaluateAsync(effectiveCancellation);
            NotifyTrayEventsChanged();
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
            if (acquired) refreshLock.Release();
            refreshLifetime.Exit();
        }
    }

    public async Task SignInAsync()
    {
        try
        {
            SetAccount(null, "Waiting for Outlook sign-in...");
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
            SetAccount(null, "Waiting for account selection...");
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
        var clockFormatChanged =
            normalized.ClockFormat != Settings.ClockFormat;
        var lookAheadChanged =
            normalized.CalendarLookAheadHours != Settings.CalendarLookAheadHours;
        var calendarsChanged = !(normalized.SelectedCalendarIds ?? [])
            .ToHashSet(StringComparer.Ordinal)
            .SetEquals(Settings.SelectedCalendarIds ?? []);
        if (AppSettings.LeadTimeChanged(Settings, normalized))
        {
            await markerStore.ClearUpcomingAsync(DateTimeOffset.UtcNow, cancellationToken);
            snoozed.Clear();
        }
        Settings = await settingsStore.SaveAsync(normalized, cancellationToken);
        if (clockFormatChanged && lastCalendarSync is not null)
            ReportStatus(CalendarSyncStatus());
        if (clockFormatChanged)
            await dispatcher.InvokeAsync(() => SettingsChanged?.Invoke());
        if (lookAheadChanged || calendarsChanged) await RefreshAsync(cancellationToken);
        else await EvaluateAsync(cancellationToken);
        NotifyTrayEventsChanged();
    }

    public IReadOnlyList<CalendarEvent> GetTrayEvents() =>
        UpcomingMeetingPolicy.GetUpcoming(
            events,
            DateTimeOffset.UtcNow,
            Settings.UpcomingMeetingCount,
            ignoreEventsWithoutMeetingLink: Settings.IgnoreEventsWithoutMeetingLink,
            includedResponseStatuses: Settings.IncludedResponseStatuses,
            includeInProgress: true,
            excludedSubjectKeywords: Settings.ExcludedSubjectKeywords);

    public IReadOnlyList<CalendarEvent> GetOverlappingEvents(
        CalendarEvent selected) =>
        ReminderOverlapPolicy.GetGroup(
            events,
            selected,
            DateTimeOffset.UtcNow,
            Settings.IgnoreEventsWithoutMeetingLink,
            Settings.IncludedResponseStatuses,
            Settings.ExcludedSubjectKeywords);

    public bool HasImminentReminder(TimeSpan buffer, DateTimeOffset now)
    {
        var marked = markerStore.Current(now);
        var lead = TimeSpan.FromSeconds(AppSettings.EffectiveLeadSeconds(Settings));
        var eligible = events.Where(calendarEvent =>
            MeetingEligibility.IsEligible(
                calendarEvent,
                Settings.IncludedResponseStatuses,
                Settings.IgnoreEventsWithoutMeetingLink,
                Settings.ExcludedSubjectKeywords));
        if (eligible.Any(calendarEvent =>
                !marked.Contains(ReminderPolicy.EventKey(calendarEvent)) &&
                UpdateSafetyPolicy.IsReminderImminent(
                    calendarEvent.Start - lead,
                    calendarEvent.End,
                    now,
                    buffer)))
        {
            return true;
        }
        return snoozed.Values.Any(value =>
            UpdateSafetyPolicy.IsReminderImminent(
                value.WakeAt,
                value.Event.End,
                now,
                buffer));
    }

    public DateTimeOffset? Snooze(CalendarEvent calendarEvent)
    {
        var wakeAt = SnoozePolicy.GetNextWake(
            calendarEvent.Start,
            DateTimeOffset.UtcNow,
            AppSettings.EffectiveSnoozeSeconds(Settings));
        if (wakeAt is not null)
            snoozed[ReminderPolicy.EventKey(calendarEvent)] = (calendarEvent, wakeAt.Value);
        return wakeAt;
    }

    public async Task PauseAsync(TimeSpan? duration)
    {
        var paused = AppSettings.Normalize(Settings with
        {
            PauseIndefinitely = duration is null,
            PauseUntil = duration is null
                ? null
                : DateTimeOffset.UtcNow + duration.Value,
        });
        Settings = await settingsStore.SaveAsync(paused);
        ReportStatus(PauseStatus ?? "Reminders are paused.");
        await dispatcher.InvokeAsync(() => PauseStateChanged?.Invoke());
    }

    public async Task ResumeAsync()
    {
        if (!IsPaused && Settings.PauseUntil is null) return;
        var resumed = AppSettings.Normalize(Settings with
        {
            PauseIndefinitely = false,
            PauseUntil = null,
        });
        Settings = await settingsStore.SaveAsync(resumed);
        ReportStatus("Reminders resumed.");
        await dispatcher.InvokeAsync(() => PauseStateChanged?.Invoke());
        await EvaluateAsync();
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
            if (!Settings.PauseIndefinitely &&
                Settings.PauseUntil is { } pauseUntil &&
                pauseUntil <= now)
            {
                Settings = await settingsStore.SaveAsync(
                    AppSettings.Normalize(Settings with { PauseUntil = null }),
                    cancellationToken);
                await dispatcher.InvokeAsync(() => PauseStateChanged?.Invoke());
            }
            if (PausePolicy.IsPaused(Settings, now)) return;
            var due = ReminderPolicy.GetDue(
                events,
                now,
                TimeSpan.FromSeconds(AppSettings.EffectiveLeadSeconds(Settings)),
                markerStore.Current(now),
                Settings.IgnoreEventsWithoutMeetingLink,
                Settings.IncludedResponseStatuses,
                Settings.ExcludedSubjectKeywords);
            foreach (var calendarEvent in due)
            {
                await dispatcher.InvokeAsync(() => ReminderReady?.Invoke(calendarEvent));
            }
            foreach (var (key, value) in snoozed.ToArray())
            {
                var current = events.FirstOrDefault(calendarEvent =>
                    ReminderPolicy.EventKey(calendarEvent) == key);
                if (current is null ||
                    !MeetingEligibility.IsEligible(
                        current,
                        Settings.IncludedResponseStatuses,
                        Settings.IgnoreEventsWithoutMeetingLink,
                        Settings.ExcludedSubjectKeywords))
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
            NotifyTrayEventsChanged();
        }
    }

    public async Task MarkReminderShownAsync(CalendarEvent calendarEvent)
    {
        try
        {
            await markerStore.MarkAsync(
                ReminderPolicy.EventKey(calendarEvent),
                calendarEvent.Start,
                calendarEvent.End + TimeSpan.FromMinutes(5));
        }
        catch (Exception ex) when (
            ex is System.IO.IOException or
            UnauthorizedAccessException or
            System.Text.Json.JsonException)
        {
            ReportStatus($"Reminder marker could not be saved: {ex.Message}");
        }
    }

    public void ReportStatus(string message)
    {
        Status = message;
        dispatcher.InvokeAsync(() => StatusChanged?.Invoke(message));
    }

    private string CalendarSyncStatus() =>
        $"Calendar synced " +
        TimeFormatPolicy.FormatTime(
            lastCalendarSync!.Value,
            Settings.ClockFormat) +
        $"; {lastCalendarEventCount} events in view." +
        (lastCalendarSyncWarning.Length > 0
            ? $" {lastCalendarSyncWarning}"
            : string.Empty);

    private void NotifyTrayEventsChanged()
    {
        if (!disposed)
        {
            dispatcher.InvokeAsync(() => TrayEventsChanged?.Invoke());
        }
    }

    private void ClearAccount() =>
        SetAccount(null, "Waiting for Outlook sign-in...");

    private void SetAccount(OutlookAccountInfo? account, string? status = null)
    {
        Account = account;
        AccountStatus = status ?? (
            account is null
                ? "Signed-in account details are unavailable."
                : "Signed in");
        dispatcher.InvokeAsync(() => AccountChanged?.Invoke());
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
        tokens.IdentityInvalidated -= ClearAccount;
        refreshLifetime.Dispose(() =>
        {
            refreshLock.Dispose();
            tokens.Dispose();
        });
    }
}
