# Full-screen Outlook reminders

A native Windows tray and taskbar app that shows a full-screen Outlook meeting reminder one minute before meetings by default. The lead time is configurable from 0 to 60 minutes and is saved locally.

The reminder shows a live countdown, meeting details, and a **Join meeting** button. Escape or **Dismiss** closes it. Cancelled, declined, and all-day events are excluded; repeated refreshes and restarts do not repeat the same reminder.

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

The calendar refreshes every five minutes, after wake/unlock, and on demand. Calendar ranges and recurrence occurrences are requested in UTC, then displayed in the current Windows local time so daylight-saving changes are respected.

## Attribution

`Services\OwaTokenProvider.cs` is adapted from `src\Companion.Core\OwaTokenProvider.cs` in [shanselman/opencalendarcompanion](https://github.com/shanselman/opencalendarcompanion). The Outlook REST flow and join-link behavior follow `src\OpenCalendarCompanion\OutlookRestSource.cs`. The upstream project is MIT licensed; its required copyright and license notice is included in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
