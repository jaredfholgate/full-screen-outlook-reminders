# Settings

Open **Settings** from the Into Focus tray menu. Select **Save settings** to
save changes. Use **Demo reminder** to preview a reminder without waiting for
a meeting.

## Reminder timing and appearance

| Setting | Default | Description |
|---|---|---|
| Show reminders | 1 minute | How long before a meeting to show its reminder. Choose 0-60 minutes or 0-3600 seconds. Minute values must represent a whole number of seconds. |
| Snooze interval | 1 minute | How long to snooze, from 1 second to 60 minutes. Minute values must represent a whole number of seconds. Snooze is unavailable when there is no later reminder time before the meeting starts. |
| Events shown in the tray flyout and menu | 10 | Number of current and upcoming eligible events to show, from 1 to 50. Hover over the tray icon to open the flyout, pin and resize or drag it by the header if needed, and select a meeting to open its full-screen reminder. Flyout rows use the event's Outlook category colour when available, falling back to its calendar colour. |
| Tray icon click | Show full screen next meeting | Choose to show the next meeting, the next or current meeting, Settings, the tray context menu, or the upcoming meetings flyout. |
| Start with Windows in the background | On | Start Into Focus automatically when you sign in to Windows. |
| Appearance | Follow system | Choose Follow system, Light, or Dark. |
| Clock format | 24-hour | Choose 24-hour or 12-hour times in reminders, the tray, pause controls, and calendar sync status. |
| Show each reminder on all connected screens | On | When off, reminders appear only on the primary screen. |
| Ignore events without a detected meeting link | Off | Exclude events without a supported meeting link. When off, the reminder can open the Outlook calendar item if a valid item link is available. |
| Exclude subject keywords | OOO, OOF | Comma-separated case-insensitive words or phrases to exclude from reminders and tray event lists. Matches use word boundaries, so `OOF` does not match `Proof` or `Roof`. Clear the field to disable exclusions; an empty saved list stays cleared after restart. |
| Privacy mode | Off | Hide meeting details until you select **Reveal meeting details** on the reminder. |
| Meeting responses to show | Accepted / organizer | Choose Accepted / organizer, Tentative, Not responded, Declined, and Other / unknown. Select at least one. Cancelled and all-day events are always excluded. |

## Reminder sounds

| Setting | Default | Description |
|---|---|---|
| Play a sound for reminders | On | Play a sound for automatic reminders. Manual meeting previews do not play one. |
| Reminder sound | Windows calendar reminder | Choose Bright chime, Two-note chime, Soft pulse, Windows calendar reminder, Windows new email notification, or a custom WAV file. Use **Preview** to hear the selection. Windows sounds follow the current Windows sound scheme and may differ from Outlook Classic's reminder sound. |
| Custom reminder sound | None | Choose a local 16-bit PCM WAV file, mono or stereo, 8-48 kHz, 0.05-30 seconds, and at most 5 MB. Into Focus copies it to its data folder. Cancelling or choosing an invalid file keeps the previous custom sound. |

## Account and calendar sync

The **Account** section shows the signed-in Outlook account when its details
are available. Use **Sign in or retry** if connection fails, or **Switch
account** to use a different account.

| Setting | Default | Description |
|---|---|---|
| Look ahead for meetings | 48 hours | Fetch events 1-168 hours ahead. |
| Calendars | Primary calendar | The primary calendar is always included. Select additional calendars from the signed-in account; unavailable saved calendars remain visible so you can remove them. |

The calendar sync section shows progress, the last result, and any selected
calendars that failed to sync. Select **Refresh now** to sync immediately.

## Updates

| Setting | Default | Description |
|---|---|---|
| Check for stable updates automatically at startup | Off | Check for a new stable release when the app starts. You can always select **Check for updates** manually. |
| Automatically install verified updates and restart | Off | Allow future stable updates to install automatically. Automatic checks must also be enabled. Installation waits while a reminder or sign-in window is open, calendar data is unavailable, or an undismissed reminder is due within five minutes. |

The Updates section shows the installed version, latest stable version, and
update status. **Upgrade and restart** appears when a newer valid stable release
is available.

## Pause reminders

From the tray menu, choose **Pause all reminders** for 15 minutes, 30 minutes,
one hour, or until resumed. Choose **Resume all reminders** to end the pause.
The pause is saved across restarts. Manual meeting previews remain available
while paused and do not clear it.

## Where settings are stored

Settings are stored in `settings.json` in the data folder chosen during
installation. A fresh install defaults to the installation folder; reinstalling
without a new `-DataDirectory` retains the configured folder. Source builds
without `data-location.txt` beside the executable use `%LOCALAPPDATA%\IntoFocus`.
