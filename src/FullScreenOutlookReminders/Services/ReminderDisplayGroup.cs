using System.Drawing;
using System.Windows;
using FullScreenOutlookReminders.Core;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;

namespace FullScreenOutlookReminders.Services;

public sealed class ReminderDisplayGroup : IDisposable
{
    private readonly CalendarEvent calendarEvent;
    private readonly IReadOnlyList<CalendarEvent> group;
    private readonly bool showOnAllScreens;
    private readonly int snoozeSeconds;
    private readonly TimeSpan? autoDismiss;
    private readonly bool privacyMode;
    private bool isPaused;
    private readonly List<ReminderWindow> windows = [];
    private bool joinStarted;
    private bool dismissed;
    private bool rebuilding;
    private CalendarEvent selectedEvent;
    private bool privacyRevealed;

    public ReminderDisplayGroup(
        CalendarEvent calendarEvent,
        bool showOnAllScreens,
        int snoozeSeconds = 60,
        TimeSpan? autoDismiss = null,
        IReadOnlyList<CalendarEvent>? group = null,
        bool privacyMode = false,
        bool isPaused = false)
    {
        this.calendarEvent = calendarEvent;
        this.group = group ?? [calendarEvent];
        selectedEvent = calendarEvent;
        this.showOnAllScreens = showOnAllScreens;
        this.snoozeSeconds = snoozeSeconds;
        this.autoDismiss = autoDismiss;
        this.privacyMode = privacyMode;
        this.isPaused = isPaused;
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        RebuildWindows();
    }

    public event Action? Closed;
    public event Func<CalendarEvent, bool>? JoinRequested;
    public event Action<CalendarEvent>? OpenOutlookRequested;
    public event Action<CalendarEvent>? SnoozeRequested;
    public event Action<TimeSpan?>? PauseRequested;
    public event Action? ResumeRequested;

    public bool IsFor(CalendarEvent candidate) =>
        group.Any(meeting =>
            ReminderPolicy.EventKey(meeting) == ReminderPolicy.EventKey(candidate));

    public void Activate() =>
        windows.FirstOrDefault()?.Activate();

    public void SetPaused(bool paused)
    {
        isPaused = paused;
        UpdateWindows();
    }

    public void CaptureFirstWindow(string path) =>
        windows.FirstOrDefault()?.CaptureToPng(path);

    private void RebuildWindows()
    {
        var previous = windows.ToArray();
        rebuilding = true;
        foreach (var window in previous)
        {
            window.Dismissed -= Dismiss;
            window.Snoozed -= Snooze;
            window.JoinRequested -= Join;
            window.OpenOutlookRequested -= OpenOutlook;
            window.MeetingSelected -= SelectMeeting;
            window.RevealRequested -= Reveal;
            window.PauseRequested -= Pause;
            window.ResumeRequested -= Resume;
            window.Closed -= WindowClosed;
            window.Close();
        }
        windows.Clear();
        rebuilding = false;
        if (dismissed) return;

        var displays = Screen.AllScreens
            .Select(screen => new DisplayBounds(
                screen.DeviceName,
                screen.Bounds.Left,
                screen.Bounds.Top,
                screen.Bounds.Width,
                screen.Bounds.Height,
                screen.Primary));
        var selected = ReminderDisplayPolicy.Select(displays, showOnAllScreens);
        if (selected.Count == 0)
        {
            selected = [new DisplayBounds(
                Screen.PrimaryScreen?.DeviceName ?? "Primary",
                Screen.PrimaryScreen?.Bounds.Left ?? 0,
                Screen.PrimaryScreen?.Bounds.Top ?? 0,
                Screen.PrimaryScreen?.Bounds.Width ?? 1280,
                Screen.PrimaryScreen?.Bounds.Height ?? 720,
                true)];
        }
        foreach (var display in selected)
        {
            var window = new ReminderWindow(
                calendarEvent,
                new Rectangle(display.Left, display.Top, display.Width, display.Height),
                snoozeSeconds,
                autoDismiss);
            window.Dismissed += Dismiss;
            window.Snoozed += Snooze;
            window.JoinRequested += Join;
            window.OpenOutlookRequested += OpenOutlook;
            window.MeetingSelected += SelectMeeting;
            window.RevealRequested += Reveal;
            window.PauseRequested += Pause;
            window.ResumeRequested += Resume;
            window.Closed += WindowClosed;
            windows.Add(window);
            window.Show();
            window.ShowMeeting(
                selectedEvent,
                group,
                privacyMode,
                privacyRevealed,
                isPaused);
        }
    }

    private void Join(CalendarEvent meeting)
    {
        if (joinStarted) return;
        joinStarted = true;
        if (JoinRequested?.Invoke(meeting) == true)
        {
            Dismiss();
            return;
        }
        joinStarted = false;
    }

    private void OpenOutlook(CalendarEvent meeting) =>
        OpenOutlookRequested?.Invoke(meeting);

    private void Snooze(CalendarEvent meeting)
    {
        if (dismissed) return;
        SnoozeRequested?.Invoke(meeting);
        Dismiss();
    }

    private void SelectMeeting(CalendarEvent meeting)
    {
        if (!group.Any(candidate =>
                ReminderPolicy.EventKey(candidate) == ReminderPolicy.EventKey(meeting)))
        {
            return;
        }
        selectedEvent = meeting;
        privacyRevealed = false;
        joinStarted = false;
        UpdateWindows();
    }

    private void UpdateWindows()
    {
        foreach (var window in windows)
        {
            window.ShowMeeting(
                selectedEvent,
                group,
                privacyMode,
                privacyRevealed,
                isPaused);
        }
    }

    private void Reveal()
    {
        privacyRevealed = true;
        UpdateWindows();
    }

    private void Pause(TimeSpan? duration) =>
        PauseRequested?.Invoke(duration);

    private void Resume() => ResumeRequested?.Invoke();

    public void Dismiss()
    {
        if (dismissed) return;
        dismissed = true;
        foreach (var window in windows.ToArray()) window.Close();
        Closed?.Invoke();
    }

    private void WindowClosed(object? sender, EventArgs args)
    {
        if (!dismissed && !rebuilding) Dismiss();
    }

    private void DisplaySettingsChanged(object? sender, EventArgs args) =>
        RebuildWindows();

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        Dismiss();
    }
}
