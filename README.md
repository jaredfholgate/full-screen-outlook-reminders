# Into Focus

<img src="assets/branding/Into-Focus-Logo.png" alt="Into Focus calendar logo" width="720">

Into Focus is a Windows tray app that turns Outlook meetings into full-screen reminders with a live countdown. It helps you notice upcoming meetings, join them on time, and transition out of focused work. The stronger visual interruption may be especially useful for neurodivergent people who miss standard notifications or lose track of time.

![Full-screen reminder with overlapping meetings](assets/screenshots/Reminder-Dark-Overlap.png)

Reminders can appear on all screens, play a sound, and show overlapping meetings. You can join a meeting, open its calendar item, snooze it, or pause reminders.

Into Focus is an independent, unofficial app. It is not a Microsoft product and is not affiliated with, endorsed by, or supported by Microsoft.

## Install

You need Windows 10 or 11 (x64 or ARM64), the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), and an Outlook account that can sign in to Outlook on the web.

1. Download the [PowerShell installer](https://github.com/jaredfholgate/into-focus/blob/main/tools/Install-IntoFocus.ps1) using GitHub's **Download raw file** button.
1. Review the script, then run it from its downloaded folder:

   ```powershell
   & .\Install-IntoFocus.ps1
   ```

The installer downloads and verifies the latest stable release and installs it for your Windows user. It starts the app unless you pass `-NoStart`. To install a specific release or select a data folder, use `-Version vX.Y.Z` or `-DataDirectory 'D:\Into Focus Data'`. Add `-DesktopShortcut`, `-StartMenuShortcut`, or both to create current-user shortcuts. Shortcut links launch the installed app with `--supervisor`; omitting a switch leaves any existing shortcut unchanged.

The app is unsigned, so Windows may show an unknown-publisher or SmartScreen warning. Continue only after verifying the repository, release, and checksum; checksums verify integrity, not the publisher.

## Configure

Open **Settings** from the Into Focus tray menu. Sign in to Outlook if prompted, choose your calendars, and select **Save settings** after making changes.

- Set when reminders appear, the snooze interval, and how far ahead to look for meetings.
- Choose which meeting responses to show and whether to ignore events without a meeting link.
- Customize screens, appearance, clock format, privacy mode, and reminder sounds.
- Choose the tray icon action, whether to start with Windows, and whether to check for or install updates automatically.

The primary calendar is always included. By default, reminders appear one minute before a meeting on all screens and play a sound; the app starts with Windows. Automatic update checks and installation are off. Hover over the tray icon to see current and upcoming meetings; select one to open its full-screen reminder. Pin the flyout and drag its header to keep it in place. The same event-count setting controls both the flyout and tray menu. Use the tray menu to pause or resume reminders, or **Demo reminder** in Settings to preview one.

See the [settings reference](https://github.com/jaredfholgate/into-focus/blob/main/docs/settings.md) for all options and defaults.

## Privacy and sign-in

Into Focus uses Outlook on the web to access your calendars. Organization policies and Conditional Access still apply, and changes to Outlook on the web may affect the app. Outlook sign-in data and app settings are stored locally; the Outlook access token is kept in memory only.

For help, see [Support](https://github.com/jaredfholgate/into-focus/blob/main/SUPPORT.md). To contribute, see [Contributing](https://github.com/jaredfholgate/into-focus/blob/main/CONTRIBUTING.md) and the [design notes](https://github.com/jaredfholgate/into-focus/blob/main/docs/design.md).

Into Focus is licensed under the [MIT License](https://github.com/jaredfholgate/into-focus/blob/main/LICENSE); see [third-party notices](https://github.com/jaredfholgate/into-focus/blob/main/THIRD-PARTY-NOTICES.txt) for attribution.
