# Full-screen Outlook reminders

A native Windows tray and taskbar app that shows a full-screen Outlook meeting reminder one minute before meetings by default. The reminder appears on every connected screen by default; **Settings** can limit it to the primary screen. Reminder timing supports minutes or seconds, from zero to one hour.

The reminder shows a live countdown, meeting details, **Join meeting**, and **Open in Outlook**. **Snooze** supports a configurable meeting-relative interval and is hidden at one minute or less. **Pause** can hold automatic reminders for 15 minutes, 30 minutes, one hour, or until resumed. Escape or **Dismiss** closes every screen.

The tray menu lists the next ten eligible events by default, with a configurable count and look-ahead. Selecting one opens that reminder; left-clicking the tray icon opens the nearest one, even after dismissal. Overlapping meetings appear as clickable links inside the reminder and remain available when switching. Repeated refreshes and restarts do not repeat scheduled reminders.

The app follows the Windows light/dark theme by default, with Light or Dark overrides in **Settings**. Privacy mode can hide meeting names and details until **Reveal meeting details** is selected. Reminder sounds are on by default; **Settings** offers several built-in Windows notification sounds and a Preview button. Manual tray previews do not play sounds.

Only accepted and organizer-owned meetings are included by default. Response types are independently selectable in **Settings**, including tentative, unanswered, declined, and unknown. Cancelled/all-day events remain excluded, and events without a detected meeting link can optionally be ignored. Additional calendars from the same signed-in Outlook account can be selected from the calendar list; the primary calendar is always included.

## Authentication and privacy

The application deliberately uses the Outlook-on-the-web authentication mechanism from [Scott Hanselman's Open Calendar Companion](https://github.com/shanselman/opencalendarcompanion):

1. A hidden WebView2 loads Outlook on the web and uses Windows single sign-on. If silent sign-in stalls, the sign-in window becomes visible.
1. Outlook's own bearer token is captured from its service requests and retained in memory only.
1. The token authenticates requests to Outlook REST `calendarview`, including expanded recurring occurrences. No app registration, client secret, or separate Microsoft Graph consent is used.

Only the WebView2 profile is persisted so Outlook sign-in can continue across runs. Settings, and hashed reminder occurrence identifiers used for deduplication, are stored under `%LOCALAPPDATA%\FullScreenOutlookReminders`. Tokens and event details are not written to disk or logged.

This is an unofficial application and depends on Outlook on the web's current behavior. It can stop working if Microsoft changes that service. Organization policy and Conditional Access still apply. A successful Outlook-on-the-web session in Edge is required.

## Run

Requirements: Windows 10 or 11, Microsoft Edge WebView2 Runtime, and .NET 10 SDK to build from source.

```powershell
dotnet run --project src\FullScreenOutlookReminders
```

On first normal launch, the app keeps a tray icon running and enables **Start with Windows** in the current user's `Run` key. Change either in **Settings**. Windows startup launches it with `--background`.

To exercise the full-screen UI without a mailbox, WebView2 sign-in, or startup registration:

```powershell
dotnet run --project src\FullScreenOutlookReminders -- --demo --demo-seconds=60
```

`--demo-auto-dismiss=3` is available for automated smoke checks. The demo never contacts Outlook and does not change Windows startup settings.

## Build and install

```powershell
dotnet restore FullScreenOutlookReminders.slnx
dotnet build FullScreenOutlookReminders.slnx -c Release
dotnet test FullScreenOutlookReminders.slnx -c Release
dotnet publish src\FullScreenOutlookReminders `
  -c Release -r win-x64 --self-contained `
  -o artifacts\win-x64
```

Copy `artifacts\win-x64\FullScreenOutlookReminders.exe` to a permanent writable folder such as `%LOCALAPPDATA%\Programs\FullScreenOutlookReminders`, then run it. The published executable is self-contained; the WebView2 Runtime must still be installed. While the app is running, Windows lets you pin its taskbar button manually. Windows does not permit an app to silently pin itself.

The calendar refreshes every five minutes, after wake/unlock, and on demand. The look-ahead defaults to 48 hours and is configurable. Calendar ranges and recurrence occurrences are requested in UTC, then displayed in the current Windows local time so daylight-saving changes are respected. A selected calendar that fails to sync is reported while successful calendars continue to work.

Automatic update checks are off by default and can be enabled in **Settings**. Manual checks are always available. A download is never installed until the user confirms **Install and restart**. Update assets are selected from this repository's latest GitHub release and SHA-256 checked before replacement; the current per-user installation path is required. Releases are not code-signed, so a checksum is integrity checking, not authentication or a code-signing guarantee.

## Continuous integration and releases

The **Build** workflow runs on pull requests and pushes. It restores dependencies, runs the full test suite, and only after tests pass publishes the self-contained `win-x64` executable and required notices as a downloadable workflow artifact.

Publishing a GitHub release runs the **Release assets** workflow against that release's tag. It rebuilds and tests the tagged source, embeds the numeric release tag version, and adds `FullScreenOutlookReminders.exe`, `FullScreenOutlookReminders-win-x64.zip`, `FullScreenOutlookReminders-win-x64.sha256`, and `THIRD-PARTY-NOTICES.txt` to that existing release. The workflow does not create tags or releases. The executable includes .NET; Microsoft Edge WebView2 Runtime remains a Windows prerequisite.

## Attribution

`Services\OwaTokenProvider.cs`, Outlook origin/pagination checks, and join-link handling are adapted from the corresponding Microsoft 365 security hardening in [shanselman/opencalendarcompanion](https://github.com/shanselman/opencalendarcompanion), including [PR #83](https://github.com/shanselman/opencalendarcompanion/pull/83). The upstream project is MIT licensed; its required copyright and license notice is included in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
