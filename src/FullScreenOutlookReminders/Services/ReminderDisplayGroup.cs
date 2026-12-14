using System.Drawing;
using System.Windows;
using FullScreenOutlookReminders.Core;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;

namespace FullScreenOutlookReminders.Services;

public sealed class ReminderDisplayGroup : IDisposable
{
    private readonly CalendarEvent calendarEvent;
    private readonly bool showOnAllScreens;
    private readonly TimeSpan? autoDismiss;
    private readonly List<ReminderWindow> windows = [];
    private bool joinStarted;
    private bool dismissed;
    private bool rebuilding;

    public ReminderDisplayGroup(
        CalendarEvent calendarEvent,
        bool showOnAllScreens,
        TimeSpan? autoDismiss = null)
    {
        this.calendarEvent = calendarEvent;
        this.showOnAllScreens = showOnAllScreens;
        this.autoDismiss = autoDismiss;
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        RebuildWindows();
    }

    public event Action? Closed;
    public event Action? JoinRequested;
    public event Action<CalendarEvent>? SnoozeRequested;

    public bool IsFor(CalendarEvent candidate) =>
        ReminderPolicy.EventKey(candidate) == ReminderPolicy.EventKey(calendarEvent);

    public void Activate() =>
        windows.FirstOrDefault()?.Activate();

    private void RebuildWindows()
    {
        var previous = windows.ToArray();
        rebuilding = true;
        foreach (var window in previous)
        {
            window.Dismissed -= Dismiss;
            window.Snoozed -= Snooze;
            window.JoinRequested -= Join;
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
                autoDismiss);
            window.Dismissed += Dismiss;
            window.Snoozed += Snooze;
            window.JoinRequested += Join;
            window.Closed += WindowClosed;
            windows.Add(window);
            window.Show();
        }
    }

    private void Join()
    {
        if (joinStarted) return;
        joinStarted = true;
        JoinRequested?.Invoke();
    }

    private void Snooze()
    {
        if (dismissed) return;
        SnoozeRequested?.Invoke(calendarEvent);
        Dismiss();
    }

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
