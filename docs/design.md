# Design and development notes

## Authentication and data

Into Focus uses the Outlook-on-the-web authentication mechanism from [Scott Hanselman's Open Calendar Companion](https://github.com/shanselman/opencalendarcompanion). A hidden WebView2 loads Outlook on the web and uses Windows single sign-on; the sign-in window becomes visible if silent sign-in stalls. The app captures Outlook's bearer token from service requests and retains it in memory only. It uses that token for Outlook REST account, calendar, and `calendarview` requests, including expanded recurring occurrences. No app registration, client secret, or separate Microsoft Graph consent is used.

The WebView2 profile persists sign-in. The configured data folder also holds settings, selected calendars, pause state, hashed reminder occurrence identifiers, update staging, and a bounded `diagnostics.log`. The log keeps at most 256 KB across the current and previous file, and records launch/exit reasons, process/session identifiers, exception types, and code method names, but not tokens, event details, account identifiers, exception messages, command arguments, or stack-trace file paths.

The installer writes `data-location.txt` beside `IntoFocus.exe`. A fresh install defaults to the install directory; reinstalling without `-DataDirectory` retains the configured data path. Source builds without the file use `%LOCALAPPDATA%\IntoFocus`.

## Reminder and calendar behavior

The calendar refreshes every five minutes, after wake/unlock, and on demand. Ranges and recurrence occurrences are requested in UTC and displayed in the current Windows local time. If a selected calendar fails to sync, its failure is reported while successful calendars continue to work. Safe calendar `GET` requests retry bounded transient timeouts, 429, and 5xx/network failures with backoff and a capped `Retry-After`; permanent failures remain visible.

Cancelled and all-day events are excluded. The primary calendar is always included; other selectable calendars belong to the signed-in account. Unavailable saved calendars remain visible for removal. Scheduled reminders are deduplicated across refreshes and restarts; manual previews do not mark events as shown or clear a global pause.

With a valid meeting link the primary action is **Join meeting**. Otherwise it is **Open calendar item** if Outlook supplied a valid event URL. A successful shell request closes all reminder windows; a failed launch remains visible. Snooze is hidden when no later reminder time exists before the meeting starts.

## Startup and updates

Windows startup launches a supervisor with `--supervisor`. It starts the tray worker and retries unexpected exits with bounded backoff, stopping after three fast failures. Intentional exit, update, permanent startup failure, and session ending do not trigger a restart. Supervisor diagnostics include worker PID, runtime, exit code, and restart-stop evidence; a Windows exit code alone cannot distinguish a user-initiated kill from an external termination.

The installer detects native architecture, resolves GitHub's trusted `/releases/latest` redirect, verifies the matching archive and checksum manifest, and performs a per-user install. It refuses to replace a running installation, preserves data, and rolls back replacement on failure. When the calling PowerShell is inside a Windows job, it brokers supervised launch through a temporary per-user scheduled task and verifies that the new process is outside the caller's process tree. It does not change execution policy, request elevation, or alter the startup preference.

The updater discovers stable versions via GitHub's canonical `/releases/latest` redirect, rejects untrusted or malformed destinations, constructs asset URLs from the trusted repository and tag, and checks SHA-256 hashes. The updater executable is copied into the per-user installation directory and re-hashed while write/delete-locked before execution. Checksums do not authenticate the publisher; releases are unsigned. Automatic installation requires separate opt-in and is deferred during reminders or Outlook sign-in, when calendar data is unavailable, or when an undismissed reminder is due within five minutes.

## Build and run

Building requires Windows 10 or 11, the WebView2 Runtime, and the .NET 10 SDK.

```powershell
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj
```

To preview the UI without a mailbox, WebView2 sign-in, or startup registration:

```powershell
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj -- --demo --demo-seconds=60
```

`--demo-auto-dismiss=3` supports automated smoke checks. `--demo-no-link` previews the calendar-item fallback, and `--demo-no-item-link` previews an event without a safe event URL. Demo mode does not contact Outlook or change Windows startup settings.

```powershell
dotnet restore IntoFocus.slnx
dotnet build IntoFocus.slnx -c Release
dotnet test IntoFocus.slnx -c Release
foreach ($rid in @('win-x64', 'win-arm64')) {
  dotnet publish src\FullScreenOutlookReminders\IntoFocus.csproj `
    -c Release -r $rid --self-contained `
    -o "artifacts\$rid"
}
```

Published executables are self-contained but still require the WebView2 Runtime. Users can pin the taskbar button manually; Windows does not permit silent pinning.

## CI and releases

The Build workflow restores dependencies, runs tests and installer self-tests, then publishes self-contained x64 and ARM64 packages. Publishing a GitHub release runs the Release assets workflow against its tag, rebuilds and tests the source, embeds the numeric tag version, and uploads an archive and checksum manifest per architecture. Each archive contains the executable, README, and third-party notices. Standalone x64 assets remain for the updater's verified fallback. The workflow does not create tags or releases; ARM64 is cross-compiled without hardware runtime validation in CI.

The repository was renamed from `jaredfholgate/full-screen-outlook-reminders`; GitHub preserves web redirects. Current releases use the `IntoFocus` project, executable, archive, and checksum names.

## Attribution

`Services\OwaTokenProvider.cs`, Outlook origin/pagination checks, and join-link handling are adapted from Microsoft 365 security hardening in [shanselman/opencalendarcompanion](https://github.com/shanselman/opencalendarcompanion), including [PR #83](https://github.com/shanselman/opencalendarcompanion/pull/83). The upstream project is MIT licensed; its required notice is in [THIRD-PARTY-NOTICES.txt](../THIRD-PARTY-NOTICES.txt).
