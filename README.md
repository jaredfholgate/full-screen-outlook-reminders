# Into Focus

<img src="assets/branding/Into-Focus-Logo.png" alt="Into Focus calendar logo" width="720">

**Into Focus** is a native Windows tray and taskbar app that turns Outlook meetings into prominent full-screen reminders with a live countdown. It is intended for people who are prone to missing standard calendar notifications or losing track of an approaching meeting while focused elsewhere. Some neurodivergent people may find the stronger visual interruption useful, as may anyone who benefits from a clearer transition into the next meeting.

![Full-screen reminder with overlapping meetings](assets/screenshots/Reminder-Dark-Overlap.png)

With a valid detected meeting link, the primary action is **Join meeting**. Without one, the reminder says that the event has no meeting link and the primary action becomes **Open calendar item** when Outlook supplied a valid event URL. Opening an external link closes every copy of the reminder only after Windows accepts the shell request; a launch failure remains visible and leaves the reminder open. **Snooze** and **Pause** remain available, with **Close** for manual previews and **Dismiss** for scheduled reminders, and overlapping meetings can be selected from the reminder.

The app is independent and unofficial. Although the author works for Microsoft, this app is not a Microsoft product and is not affiliated with, endorsed by, or supported by Microsoft.

## Install from a release

Requirements: Windows 10 or 11 and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

1. Download the checked-in [PowerShell installer](https://github.com/jaredfholgate/into-focus/blob/main/tools/Install-IntoFocus.ps1).
1. Review the script, then run it from its downloaded folder:

```powershell
& .\Install-IntoFocus.ps1
```

The script detects the native Windows architecture, resolves the latest stable tag through GitHub's trusted `/releases/latest` web redirect, downloads one matching `IntoFocus-win-x64.zip` or `IntoFocus-win-arm64.zip` plus its checksum manifest, validates every file, and performs the per-user install. Users do not download the archive or separate support files manually. Pass `-Version vX.Y.Z` to pin a release, `-DataDirectory 'D:\Into Focus Data'` to use a custom absolute data path, or `-NoStart` to install without starting the app. A fresh install stores application data in the install directory; reinstalling without `-DataDirectory` retains the previously configured value from `data-location.txt`. The installer refuses to replace a running installed process, retains existing settings/WebView2/reminder data, and rolls back replacement on failure. When the calling PowerShell is inside a Windows job, the installer brokers the supervised launch through a temporary per-user Task Scheduler task and verifies the new process is outside the caller's process tree before deleting the task; a broker failure stops with an explicit error instead of leaving a process tied to the installer job. It does not change your PowerShell execution policy, request elevation, or alter your startup preference.

The executable is currently unsigned. Windows may show a SmartScreen or unknown-publisher warning; continue only after verifying the repository, release, and checksum. On first normal launch, Into Focus starts in the background and can enable **Start with Windows** in Settings. The configured data folder retains settings, selected calendars, pause state, reminder markers, diagnostics, update staging, and WebView2 sign-in.

## Settings

All settings are saved as `settings.json` under the data folder selected by the installer when **Save settings** is selected. The app reads `data-location.txt` beside `IntoFocus.exe`; source builds without that file use `%LOCALAPPDATA%\IntoFocus`. The **Save settings**, **Demo reminder**, and validation feedback remain outside the scrollable settings content.

| Setting | Default | Behavior |
|---|---|---|
| Show reminders | 1 minute | Minutes accept 0-60 in exact whole-second increments; seconds accept 0-3600 whole seconds. Controls the countdown lead time and when a reminder becomes due. |
| Snooze interval | 1 minute | Minutes accept 1/60-60, converted to exact whole seconds; seconds accept 1-3600. Snooze is hidden when no later reminder time exists before the meeting starts. |
| Events shown in the tray menu | 10 | 1-50 eligible current and upcoming events, ordered by start time. |
| Tray icon click | Show full screen next meeting | Choose to show the next meeting, the current or next meeting, Settings, or the tray context menu. |
| Start with Windows | On | Adds or removes a supervised current-user background launch entry. The supervisor restarts unexpected worker exits with bounded backoff and stops for intentional exit, update, permanent startup, or session-ending states. |
| Appearance | Follow system | Follow system, Light, or Dark. |
| Clock format | 24-hour | Displays reminder, overlap, tray, pause-until, and calendar-sync times in 24-hour (`HH:mm`) or 12-hour (`h:mm tt`) format. Dates and local time zone handling are unchanged. |
| Show each reminder on all connected screens | On | Off limits the reminder to the primary screen. |
| Ignore events without a detected meeting link | Off | On excludes meetings without a validated supported meeting URL. When off, a missing-link event can open its exact Outlook calendar item instead. |
| Privacy mode | Off | Hides meeting details until **Reveal meeting details** is selected on that reminder. |
| Meeting responses to show | Accepted / organizer | Independently select Accepted / organizer, Tentative, Not responded, Declined, and Other / unknown. At least one response type is required. Cancelled and all-day events remain excluded. |
| Play a sound for reminders | On | Applies only to automatic reminder playback; manual tray previews do not play a sound. |
| Reminder sound | Windows calendar reminder | Bright chime, Two-note chime, Soft pulse, the current Windows calendar-reminder or new-email notification sound, or a Custom WAV file. Windows choices are read from the current sound scheme at playback time and are never copied; they may differ from Outlook Classic's own configured reminder sound. Bundled sounds are original, distinct PCM WAV files. **Preview** uses the same playback path as reminders. Legacy system-sound choices migrate to the closest bundled sound; explicitly saved choices remain unchanged. |
| Custom reminder sound | None | Choose a local 16-bit PCM WAV (mono or stereo, 8-48 kHz, at least 0.05 and at most 30 seconds, up to 5 MB). Into Focus copies it to its per-user data folder; cancelling or choosing an invalid file preserves the previous custom sound. |
| Look ahead for meetings | 48 hours | 1-168 hours. The calendar sync section shows sync progress, last result, and selected calendar failures. |
| Calendars | Primary calendar | The primary calendar is always included. Other calendars are selectable only from the signed-in Outlook account, and unavailable saved calendars remain visible so they can be removed. |
| Check for stable updates automatically at startup | Off | Manual **Check for updates** is always available in Settings. A repository with no published stable release is shown as such, rather than as an update error. |
| Automatically install verified updates and restart | Off | Opt-in consent to future unattended stable updates. It requires automatic checks. Installation/restart is deferred while a reminder or Outlook sign-in window is open, calendar data is unavailable, or an undismissed reminder is due within five minutes. |

The **Account** section identifies the authenticated Outlook account by display name and email when Outlook provides it. **Sign in or retry** and **Switch account** clear stale account identity, and an unavailable profile is shown explicitly rather than inferred from Windows or a calendar name. The separate **Calendar sync** section contains refresh status, look-ahead, calendar choices, and **Refresh now**.

**Pause all reminders** holds every automatic reminder for 15 minutes, 30 minutes, one hour, or until resumed, and the global pause is persisted. The tray menu always exposes **Pause all reminders** or **Resume all reminders**, even with no loaded calendar items. Manual meeting previews remain available while paused and do not clear the pause. Escape and the bottom action close every screen: manual previews say **Close** and do not mark the event as shown, while scheduled reminders say **Dismiss** and retain their normal shown-event suppression. Left-clicking the tray icon uses the configured action; the tray menu retains meetings through their end, labels current meetings **In progress**, and lists refresh, sign-in, Settings, and exit actions. The demo remains available from Settings. Repeated refreshes and restarts do not repeat scheduled reminders.

## Authentication and privacy

The application deliberately uses the Outlook-on-the-web authentication mechanism from [Scott Hanselman's Open Calendar Companion](https://github.com/shanselman/opencalendarcompanion):

1. A hidden WebView2 loads Outlook on the web and uses Windows single sign-on. If silent sign-in stalls, the sign-in window becomes visible.
1. Outlook's own bearer token is captured from its service requests and retained in memory only.
1. The token authenticates requests to Outlook REST account, calendar, and `calendarview` endpoints, including expanded recurring occurrences. No app registration, client secret, or separate Microsoft Graph consent is used.

Only the WebView2 profile is persisted so Outlook sign-in can continue across runs. Settings, hashed reminder occurrence identifiers used for deduplication, and a bounded privacy-safe `diagnostics.log` are stored in the configured data folder. The diagnostic log keeps at most 256 KB across the current and previous file and records only launch/exit reasons, process/session identifiers, exception types, and code method names. When started at sign-in, the supervisor adds worker PID, runtime, exit-code, and restart-stop evidence even when the worker cannot write its own exit. It cannot distinguish a user-initiated kill from an external process termination solely from a Windows exit code. The log does not record tokens, event details, account identifiers, exception messages, command arguments, or stack-trace file paths.

This is an unofficial application and depends on Outlook on the web's current behavior. It can stop working if Microsoft changes that service. Organization policy and Conditional Access still apply. A successful Outlook-on-the-web session in Edge is required.

## Run

Requirements: Windows 10 or 11, Microsoft Edge WebView2 Runtime, and .NET 10 SDK to build from source.

```powershell
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj
```

On first normal launch, the app keeps a tray icon running and enables **Start with Windows** in the current user's `Run` key. Change either in **Settings**. Windows startup launches the supervisor with `--supervisor`; it starts the background tray worker and replaces it only after an unexpected exit. The supervisor retries three fast failures with backoff and then stops, logging the final exit code and exhausted restart count rather than looping forever. A tray **Exit** remains intentional and is not restarted.

To exercise the full-screen UI without a mailbox, WebView2 sign-in, or startup registration:

```powershell
dotnet run --project src\FullScreenOutlookReminders\IntoFocus.csproj -- --demo --demo-seconds=60
```

`--demo-auto-dismiss=3` is available for automated smoke checks. `--demo-no-link` previews the exact-calendar-item fallback, while `--demo-no-item-link` previews the state where Outlook supplied no safe event URL. The demo never contacts Outlook and does not change Windows startup settings.

## Build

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

The published executables are self-contained; the WebView2 Runtime must still be installed. While the app is running, Windows lets you pin its taskbar button manually. Windows does not permit an app to silently pin itself.

The calendar refreshes every five minutes, after wake/unlock, and on demand. Calendar ranges and recurrence occurrences are requested in UTC, then displayed in the current Windows local time so daylight-saving changes are respected. A selected calendar that fails to sync is reported while successful calendars continue to work. Transient Settings success messages clear after a few seconds; actionable errors and calendar/update operation status remain visible.
Safe calendar `GET` requests retry bounded transient timeouts, 429, and 5xx/network failures with backoff; permanent 4xx/authentication, unsafe redirect, configuration and parsing failures remain visible. Retry-After is honored when available and capped so refresh never loops indefinitely.

The **Updates** section shows the running version, latest stable version when one exists, check/download/verification/install status, and an **Upgrade** action only for a newer valid stable release. Version discovery follows GitHub's canonical `/releases/latest` redirect and rejects untrusted or malformed destinations without using the REST API quota. Asset URLs are then constructed from the trusted [jaredfholgate/into-focus](https://github.com/jaredfholgate/into-focus) release tag and SHA-256 checked before replacement. The verified updater executable is copied into the per-user installation directory, re-hashed while write/delete-locked, and only then started; the mutable data-directory staging copy is never executed. The current per-user installation path is required. Lookup failures, including web throttling, remain explicit update errors rather than reporting the app as current. Automatic installation requires the separate opt-in. Releases are not code-signed, so a checksum is integrity checking, not publisher authentication or a code-signing guarantee.

The repository was renamed from `jaredfholgate/full-screen-outlook-reminders`. GitHub preserves web redirects. Releases produced from this version use the `IntoFocus` project, executable, archive, and checksum names.

## Continuous integration and releases

The **Build** workflow runs on pull requests and pushes. It restores dependencies, runs the full test suite and installer self-tests, and only after they pass publishes self-contained `win-x64` and native `win-arm64` executables as one ZIP per architecture.

Publishing a GitHub release runs the **Release assets** workflow against that release's tag. It rebuilds and tests the tagged source, embeds the numeric release tag version, and adds one `IntoFocus` ZIP plus checksum manifest for each supported architecture. Each ZIP contains the self-contained `IntoFocus.exe`, README, and third-party notices. Standalone x64 executable/notice/checksum assets remain for the updater's verified raw-asset fallback. The workflow does not create tags or releases. ARM64 publishing is cross-compiled on the Windows runner; hardware runtime validation is not performed in CI. Microsoft Edge WebView2 Runtime remains a Windows prerequisite.

## Attribution

`Services\OwaTokenProvider.cs`, Outlook origin/pagination checks, and join-link handling are adapted from the corresponding Microsoft 365 security hardening in [shanselman/opencalendarcompanion](https://github.com/shanselman/opencalendarcompanion), including [PR #83](https://github.com/shanselman/opencalendarcompanion/pull/83). The upstream project is MIT licensed; its required copyright and license notice is included in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
