using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders;

public partial class MainWindow : Window
{
    private readonly CalendarReminderCoordinator coordinator;
    private readonly WindowsStartupRegistration startup;
    private readonly UpdateCoordinator updates;
    private readonly ReminderSoundPlayer soundPlayer;
    private bool loadingLeadUnit;
    private bool leadUnitWasSeconds;
    private bool loadingSnoozeUnit;
    private bool snoozeUnitWasSeconds;
    private string? customSoundName;
    private DispatcherTimer? validationClearTimer;
    private int validationRevision;

    public MainWindow(
        CalendarReminderCoordinator coordinator,
        WindowsStartupRegistration startup,
        UpdateCoordinator updates,
        ReminderSoundPlayer soundPlayer)
    {
        InitializeComponent();
        this.coordinator = coordinator;
        this.startup = startup;
        this.updates = updates;
        this.soundPlayer = soundPlayer;
        Icon = AppIconProvider.NormalWindowIcon;
        Loaded += (_, _) => ConstrainToWorkArea();
        LoadSettings();
        coordinator.StatusChanged += message => StatusText.Text = message;
        coordinator.AccountChanged += RenderAccount;
        updates.StateChanged += RenderUpdateState;
        coordinator.CalendarsChanged += BuildCalendarChoices;
        StatusText.Text = coordinator.Status;
        RenderAccount();
        RenderUpdateState();
        BuildCalendarChoices(coordinator.AvailableCalendars);
    }

    private void LoadSettings()
    {
        var leadSeconds = AppSettings.EffectiveLeadSeconds(coordinator.Settings);
        loadingLeadUnit = true;
        leadUnitWasSeconds = coordinator.Settings.LeadTimeInSeconds;
        LeadUnitComboBox.SelectedIndex = leadUnitWasSeconds ? 1 : 0;
        LeadTimeTextBox.Text = leadUnitWasSeconds
            ? leadSeconds.ToString(CultureInfo.InvariantCulture)
            : (leadSeconds / 60m).ToString("0.###", CultureInfo.InvariantCulture);
        loadingLeadUnit = false;
        var snoozeSeconds = AppSettings.EffectiveSnoozeSeconds(coordinator.Settings);
        loadingSnoozeUnit = true;
        snoozeUnitWasSeconds = coordinator.Settings.SnoozeTimeInSeconds;
        SnoozeUnitComboBox.SelectedIndex = snoozeUnitWasSeconds ? 1 : 0;
        SnoozeTimeTextBox.Text = snoozeUnitWasSeconds
            ? snoozeSeconds.ToString(CultureInfo.InvariantCulture)
            : (snoozeSeconds / 60m).ToString("0.###", CultureInfo.InvariantCulture);
        loadingSnoozeUnit = false;
        LookAheadHoursTextBox.Text = coordinator.Settings.CalendarLookAheadHours.ToString(
            CultureInfo.InvariantCulture);
        UpcomingCountTextBox.Text = coordinator.Settings.UpcomingMeetingCount.ToString(
            CultureInfo.InvariantCulture);
        TrayClickActionComboBox.SelectedIndex = Math.Max(
            0,
            TrayClickPolicy.Choices
                .Select(choice => choice.Value)
                .ToList()
                .IndexOf(TrayClickPolicy.Normalize(
                    coordinator.Settings.TrayClickAction)));
        StartWithWindowsCheckBox.IsChecked = coordinator.Settings.StartWithWindows;
        AllScreensCheckBox.IsChecked = coordinator.Settings.ShowOnAllScreens;
        IgnoreWithoutLinkCheckBox.IsChecked =
            coordinator.Settings.IgnoreEventsWithoutMeetingLink;
        AutomaticUpdateCheckBox.IsChecked = coordinator.Settings.AutomaticUpdateChecks;
        AutomaticUpgradeCheckBox.IsChecked = coordinator.Settings.AutomaticUpgrades;
        PrivacyModeCheckBox.IsChecked = coordinator.Settings.PrivacyMode;
        PlayReminderSoundCheckBox.IsChecked = coordinator.Settings.PlayReminderSound;
        customSoundName = coordinator.Settings.CustomReminderSoundName ??
            (soundPlayer.HasCustomFile ? "custom.wav" : null);
        ReminderSoundComboBox.SelectedIndex = Array.IndexOf(
            ReminderSoundPolicy.Choices,
            ReminderSoundPolicy.Normalize(coordinator.Settings.ReminderSound));
        WindowsCalendarReminderSoundComboBoxItem.IsEnabled =
            soundPlayer.UnavailableReason("WindowsCalendarReminder") is null;
        WindowsNewEmailSoundComboBoxItem.IsEnabled =
            soundPlayer.UnavailableReason("WindowsNewEmail") is null;
        UpdateSoundControls();
        ThemeComboBox.SelectedIndex =
            ThemePolicy.Normalize(coordinator.Settings.Theme) switch
            {
                ThemePolicy.Light => 1,
                ThemePolicy.Dark => 2,
                _ => 0,
            };
        ClockFormatComboBox.SelectedIndex =
            TimeFormatPolicy.Normalize(coordinator.Settings.ClockFormat) ==
            TimeFormatPolicy.TwelveHour
                ? 1
                : 0;
        var responseStatuses = ResponseStatusPolicy.Normalize(
            coordinator.Settings.IncludedResponseStatuses);
        AcceptedResponseCheckBox.IsChecked = responseStatuses.Contains("Accepted");
        TentativeResponseCheckBox.IsChecked = responseStatuses.Contains("Tentative");
        NotRespondedResponseCheckBox.IsChecked = responseStatuses.Contains("NotResponded");
        DeclinedResponseCheckBox.IsChecked = responseStatuses.Contains("Declined");
        OtherResponseCheckBox.IsChecked = responseStatuses.Contains("Other");
    }

    internal void ShowPreviewValidation(bool success, string text) =>
        ShowValidation(success, text);

    internal void CaptureToPng(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(ActualWidth)),
            Math.Max(1, (int)Math.Ceiling(ActualHeight)),
            96,
            96,
            PixelFormats.Pbgra32);
        bitmap.Render(this);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    internal void ScrollSettingsToBottom() =>
        SettingsScroller.ScrollToBottom();

    internal void ScrollSettingsToAccount()
    {
        var offset = AccountSection
            .TransformToAncestor(SettingsScroller)
            .Transform(new System.Windows.Point(0, 0))
            .Y;
        SettingsScroller.ScrollToVerticalOffset(
            SettingsScroller.VerticalOffset + Math.Max(0, offset - 12));
    }

    internal void ScrollSettingsToSound()
    {
        var offset = ReminderSoundComboBox
            .TransformToAncestor(SettingsScroller)
            .Transform(new System.Windows.Point(0, 0))
            .Y;
        SettingsScroller.ScrollToVerticalOffset(
            SettingsScroller.VerticalOffset + Math.Max(0, offset - 180));
    }

    internal void ScrollSettingsToCalendar()
    {
        var offset = CalendarSection
            .TransformToAncestor(SettingsScroller)
            .Transform(new System.Windows.Point(0, 0))
            .Y;
        SettingsScroller.ScrollToVerticalOffset(
            SettingsScroller.VerticalOffset + Math.Max(0, offset - 24));
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        HideValidation();
        var automaticChecksWasEnabled = coordinator.Settings.AutomaticUpdateChecks;
        var automaticUpgradesWasEnabled = coordinator.Settings.AutomaticUpgrades;
        var inSeconds = LeadUnitComboBox.SelectedIndex == 1;
        if (!SettingsInput.TryReadDurationSeconds(
                LeadTimeTextBox.Text,
                inSeconds,
                allowZero: true,
                CultureInfo.CurrentCulture,
                out var leadSeconds))
        {
            ShowValidation(
                false,
                inSeconds
                    ? "Enter a lead time from 0 to 3600 whole seconds."
                    : "Enter a lead time from 0 to 60 minutes in exact whole seconds.");
            return;
        }
        if (!SettingsInput.TryReadBoundedInteger(
                LookAheadHoursTextBox.Text,
                1,
                168,
                CultureInfo.CurrentCulture,
                out var lookAheadHours))
        {
            ShowValidation(false, "Enter a look-ahead from 1 to 168 hours.");
            return;
        }
        var snoozeInSeconds = SnoozeUnitComboBox.SelectedIndex == 1;
        if (!SettingsInput.TryReadDurationSeconds(
                SnoozeTimeTextBox.Text,
                snoozeInSeconds,
                allowZero: false,
                CultureInfo.CurrentCulture,
                out var snoozeSeconds))
        {
            ShowValidation(
                false,
                snoozeInSeconds
                    ? "Enter a snooze interval from 1 to 3600 whole seconds."
                    : "Enter a snooze interval from 1/60 to 60 minutes in exact whole seconds.");
            return;
        }
        if (!SettingsInput.TryReadBoundedInteger(
                UpcomingCountTextBox.Text,
                1,
                50,
                CultureInfo.CurrentCulture,
                out var upcomingCount))
        {
            ShowValidation(false, "Enter an event count from 1 to 50.");
            return;
        }
        var includedResponseStatuses = SelectedResponseStatuses();
        if (includedResponseStatuses.Length == 0)
        {
            ShowValidation(false, "Select at least one meeting response type.");
            return;
        }
        var selectedSound = ReminderSoundPolicy.Choices[
            Math.Max(0, ReminderSoundComboBox.SelectedIndex)];
        if (soundPlayer.UnavailableReason(selectedSound) is { } unavailableSound)
        {
            ShowValidation(false, unavailableSound);
            return;
        }

        try
        {
            var settings = new AppSettings
            {
                LeadMinutes = leadSeconds / 60,
                LeadSeconds = leadSeconds,
                LeadTimeInSeconds = inSeconds,
                SnoozeSeconds = snoozeSeconds,
                SnoozeTimeInSeconds = snoozeInSeconds,
                StartWithWindows = StartWithWindowsCheckBox.IsChecked == true,
                ShowOnAllScreens = AllScreensCheckBox.IsChecked == true,
                PauseUntil = coordinator.Settings.PauseUntil,
                PauseIndefinitely = coordinator.Settings.PauseIndefinitely,
                PrivacyMode = PrivacyModeCheckBox.IsChecked == true,
                IgnoreEventsWithoutMeetingLink =
                    IgnoreWithoutLinkCheckBox.IsChecked == true,
                AutomaticUpdateChecks = AutomaticUpdateCheckBox.IsChecked == true,
                AutomaticUpgrades = AutomaticUpgradeCheckBox.IsChecked == true,
                PlayReminderSound = PlayReminderSoundCheckBox.IsChecked == true,
                ReminderSound = selectedSound,
                CustomReminderSoundName = customSoundName,
                CalendarLookAheadHours = lookAheadHours,
                UpcomingMeetingCount = upcomingCount,
                TrayClickAction =
                    TrayClickPolicy.Choices[
                        Math.Max(0, TrayClickActionComboBox.SelectedIndex)].Value,
                IncludedResponseStatuses = includedResponseStatuses,
                SelectedCalendarIds = SelectedCalendarIds(),
                Theme = ThemeComboBox.SelectedIndex switch
                {
                    1 => ThemePolicy.Light,
                    2 => ThemePolicy.Dark,
                    _ => ThemePolicy.System,
                },
                ClockFormat = ClockFormatComboBox.SelectedIndex == 1
                    ? TimeFormatPolicy.TwelveHour
                    : TimeFormatPolicy.TwentyFourHour,
            };
            await coordinator.UpdateSettingsAsync(settings);
            startup.SetEnabled(settings.StartWithWindows);
            ((App)System.Windows.Application.Current).ApplyTheme(settings.Theme);
            ShowValidation(true, "Settings saved.");
            await ((App)System.Windows.Application.Current).UpdatePreferencesChangedAsync(
                automaticChecksWasEnabled,
                automaticUpgradesWasEnabled);
        }
        catch (Exception ex)
        {
            ShowValidation(false, $"Could not save settings: {ex.Message}");
        }
    }

    private void LeadUnitComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (loadingLeadUnit) return;
        var inSeconds = LeadUnitComboBox.SelectedIndex == 1;
        if (inSeconds == leadUnitWasSeconds) return;
        if (!SettingsInput.TryReadDurationSeconds(
                LeadTimeTextBox.Text,
                leadUnitWasSeconds,
                allowZero: true,
                CultureInfo.CurrentCulture,
                out var leadSeconds))
        {
            loadingLeadUnit = true;
            LeadUnitComboBox.SelectedIndex = leadUnitWasSeconds ? 1 : 0;
            loadingLeadUnit = false;
            ShowValidation(false, "Enter a valid lead time before changing units.");
            return;
        }
        LeadTimeTextBox.Text = inSeconds
            ? leadSeconds.ToString(CultureInfo.InvariantCulture)
            : (leadSeconds / 60m).ToString("0.###", CultureInfo.InvariantCulture);
        leadUnitWasSeconds = inSeconds;
        HideValidation();
    }

    private void SnoozeUnitComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (loadingSnoozeUnit) return;
        var inSeconds = SnoozeUnitComboBox.SelectedIndex == 1;
        if (inSeconds == snoozeUnitWasSeconds) return;
        if (!SettingsInput.TryReadDurationSeconds(
                SnoozeTimeTextBox.Text,
                snoozeUnitWasSeconds,
                allowZero: false,
                CultureInfo.CurrentCulture,
                out var seconds))
        {
            loadingSnoozeUnit = true;
            SnoozeUnitComboBox.SelectedIndex = snoozeUnitWasSeconds ? 1 : 0;
            loadingSnoozeUnit = false;
            ShowValidation(false, "Enter a valid snooze interval before changing units.");
            return;
        }
        SnoozeTimeTextBox.Text = inSeconds
            ? seconds.ToString(CultureInfo.InvariantCulture)
            : (seconds / 60m).ToString("0.###", CultureInfo.InvariantCulture);
        snoozeUnitWasSeconds = inSeconds;
        HideValidation();
    }

    private void ShowValidation(bool success, string text)
    {
        var revision = ++validationRevision;
        validationClearTimer?.Stop();
        validationClearTimer = null;
        ValidationBorder.SetResourceReference(
            Border.BackgroundProperty,
            success ? "SuccessBackgroundBrush" : "ErrorBackgroundBrush");
        ValidationBorder.SetResourceReference(
            Border.BorderBrushProperty,
            success ? "SuccessBorderBrush" : "ErrorBorderBrush");
        ValidationText.SetResourceReference(
            TextBlock.ForegroundProperty,
            success ? "SuccessForegroundBrush" : "ErrorForegroundBrush");
        ValidationText.Text = text;
        ValidationBorder.Visibility = Visibility.Visible;
        if (!success) return;

        var timer = new DispatcherTimer
        {
            Interval = TransientStatusPolicy.ClearAfter,
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!ReferenceEquals(validationClearTimer, timer) ||
                !TransientStatusPolicy.ShouldClear(
                    success,
                    revision,
                    validationRevision))
            {
                return;
            }
            validationClearTimer = null;
            ValidationBorder.Visibility = Visibility.Collapsed;
        };
        validationClearTimer = timer;
        timer.Start();
    }

    private void HideValidation()
    {
        validationRevision++;
        validationClearTimer?.Stop();
        validationClearTimer = null;
        ValidationBorder.Visibility = Visibility.Collapsed;
    }

    private string[] SelectedResponseStatuses()
    {
        var statuses = new List<string>();
        if (AcceptedResponseCheckBox.IsChecked == true) statuses.Add("Accepted");
        if (TentativeResponseCheckBox.IsChecked == true) statuses.Add("Tentative");
        if (NotRespondedResponseCheckBox.IsChecked == true) statuses.Add("NotResponded");
        if (DeclinedResponseCheckBox.IsChecked == true) statuses.Add("Declined");
        if (OtherResponseCheckBox.IsChecked == true) statuses.Add("Other");
        return [.. statuses];
    }

    private void BuildCalendarChoices(IReadOnlyList<OutlookCalendarInfo> calendars)
    {
        var currentCheckboxes = CalendarChoices.Children
            .OfType<System.Windows.Controls.CheckBox>()
            .ToArray();
        var currentSelection = currentCheckboxes
            .Where(checkBox => checkBox.IsChecked == true && checkBox.Tag is string)
            .Select(checkBox => (string)checkBox.Tag!)
            .ToHashSet(StringComparer.Ordinal);
        if (currentCheckboxes.Length == 0)
        {
            currentSelection = (coordinator.Settings.SelectedCalendarIds ?? [])
                .ToHashSet(StringComparer.Ordinal);
        }
        CalendarChoices.Children.Clear();
        if (calendars.Count == 0)
        {
            var emptyState = new TextBlock
            {
                Text = "Calendar choices are not loaded yet. Sign in or refresh to retry.",
                TextWrapping = TextWrapping.Wrap,
            };
            emptyState.SetResourceReference(
                TextBlock.ForegroundProperty,
                "MutedBrush");
            CalendarChoices.Children.Add(emptyState);
        }
        else
        {
            var primary = calendars.FirstOrDefault(calendar => calendar.IsDefault);
            var primaryCalendar = new TextBlock
            {
                Text = primary is null
                    ? "Primary calendar (always included)"
                    : $"{primary.Name} (primary, always included)",
                Margin = new Thickness(0, 0, 0, 6),
            };
            primaryCalendar.SetResourceReference(
                TextBlock.ForegroundProperty,
                "ForegroundBrush");
            CalendarChoices.Children.Add(primaryCalendar);
            foreach (var calendar in calendars.Where(calendar => !calendar.IsDefault))
            {
                var checkBox = new System.Windows.Controls.CheckBox
                {
                    Content = string.IsNullOrWhiteSpace(calendar.Owner)
                        ? calendar.Name
                        : $"{calendar.Name} ({calendar.Owner})",
                    Tag = calendar.Id,
                    IsChecked = currentSelection.Contains(calendar.Id),
                    Margin = new Thickness(0, 4, 0, 0),
                };
                checkBox.SetResourceReference(
                    System.Windows.Controls.Control.ForegroundProperty,
                    "ForegroundBrush");
                CalendarChoices.Children.Add(checkBox);
            }
        }
        var listedIds = calendars.Select(calendar => calendar.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var missing in currentSelection.Where(id => !listedIds.Contains(id)))
        {
            var unavailable = new System.Windows.Controls.CheckBox
            {
                Content = $"Unavailable calendar ({missing[..Math.Min(12, missing.Length)]}...)",
                Tag = missing,
                IsChecked = true,
                Margin = new Thickness(0, 4, 0, 0),
                ToolTip = "This saved calendar could not be listed. Uncheck it to stop trying to sync it.",
            };
            unavailable.SetResourceReference(
                System.Windows.Controls.Control.ForegroundProperty,
                "MutedBrush");
            CalendarChoices.Children.Add(unavailable);
        }
    }

    internal bool CalendarChoiceBrushesMatchTheme()
    {
        var foreground = (System.Windows.Media.SolidColorBrush)
            FindResource("ForegroundBrush");
        var muted = (System.Windows.Media.SolidColorBrush)
            FindResource("MutedBrush");
        foreach (var child in CalendarChoices.Children)
        {
            var expected = child switch
            {
                System.Windows.Controls.TextBlock text
                    when text.Text.StartsWith("Calendar choices", StringComparison.Ordinal)
                    => muted.Color,
                System.Windows.Controls.CheckBox checkBox
                    when checkBox.Content?.ToString()?
                        .StartsWith("Unavailable calendar", StringComparison.Ordinal) == true
                    => muted.Color,
                _ => foreground.Color,
            };
            var actual = child switch
            {
                System.Windows.Controls.TextBlock text
                    when text.Foreground is System.Windows.Media.SolidColorBrush brush
                    => (System.Windows.Media.Color?)brush.Color,
                System.Windows.Controls.CheckBox checkBox
                    when checkBox.Foreground is System.Windows.Media.SolidColorBrush brush
                    => (System.Windows.Media.Color?)brush.Color,
                _ => null,
            };
            if (actual != expected) return false;
        }
        return true;
    }

    private string[] SelectedCalendarIds() =>
        CalendarChoices.Children
            .OfType<System.Windows.Controls.CheckBox>()
            .Where(checkBox => checkBox.IsChecked == true && checkBox.Tag is string)
            .Select(checkBox => (string)checkBox.Tag!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await coordinator.RefreshAsync();

    private async void SignIn_Click(object sender, RoutedEventArgs e) =>
        await coordinator.SignInAsync();

    private async void SwitchAccount_Click(object sender, RoutedEventArgs e) =>
        await coordinator.SwitchAccountAsync();

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) =>
        await updates.CheckAsync();

    private void AutomaticUpdateCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (AutomaticUpgradeCheckBox?.IsChecked == true)
            AutomaticUpdateCheckBox.IsChecked = true;
    }

    private void AutomaticUpgradeCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        var enabled = AutomaticUpgradeCheckBox.IsChecked == true;
        if (enabled) AutomaticUpdateCheckBox.IsChecked = true;
        AutomaticUpdateCheckBox.IsEnabled = !enabled;
    }

    private void PlayReminderSoundCheckBox_Changed(
        object sender,
        RoutedEventArgs e) =>
        UpdateSoundControls();

    private void PreviewSound_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            soundPlayer.Play(
                ReminderSoundPolicy.Choices[Math.Max(0, ReminderSoundComboBox.SelectedIndex)]);
        }
        catch (Exception ex)
        {
            ShowValidation(false, $"The selected sound could not be played: {ex.Message}");
        }
    }

    private void UpdateSoundControls()
    {
        var enabled = PlayReminderSoundCheckBox.IsChecked == true;
        var customSelected =
            ReminderSoundPolicy.Choices[Math.Max(0, ReminderSoundComboBox.SelectedIndex)] ==
            "Custom";
        var selectedSound =
            ReminderSoundPolicy.Choices[Math.Max(0, ReminderSoundComboBox.SelectedIndex)];
        var unavailableSound = soundPlayer.UnavailableReason(selectedSound);
        ReminderSoundComboBox.IsEnabled = enabled;
        PreviewSoundButton.IsEnabled = enabled && unavailableSound is null;
        ChooseCustomSoundButton.IsEnabled = enabled;
        ChooseCustomSoundButton.Visibility = customSelected
            ? Visibility.Visible
            : Visibility.Collapsed;
        CustomSoundStatusText.Visibility =
            customSelected || unavailableSound is not null ||
            ReminderSoundPolicy.WindowsEventName(selectedSound) is not null
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (customSelected)
        {
            CustomSoundStatusText.Text = customSoundName is null
                ? "Choose a 16-bit PCM WAV file, 8-48 kHz, up to 5 MB and 30 seconds."
                : $"{customSoundName} — stored by Into Focus for future reminders.";
            return;
        }
        if (unavailableSound is not null)
        {
            CustomSoundStatusText.Text = unavailableSound;
            return;
        }
        CustomSoundStatusText.Text = selectedSound switch
        {
            "WindowsCalendarReminder" =>
                "Uses the Calendar reminder sound from your current Windows sound scheme, which may differ from Outlook's custom reminder sound.",
            "WindowsNewEmail" =>
                "Uses the New email notification sound from your current Windows sound scheme, not a copied Outlook sound.",
            _ => string.Empty,
        };
    }

    private void ReminderSoundComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e) =>
        UpdateSoundControls();

    private async void ChooseCustomSound_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a custom reminder sound",
            Filter = "WAV audio (*.wav)|*.wav",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var info = await soundPlayer.ImportCustomAsync(dialog.FileName);
            customSoundName = Path.GetFileName(dialog.FileName);
            UpdateSoundControls();
            ShowValidation(
                true,
                $"{customSoundName} is ready ({info.Duration.TotalSeconds:0.0} seconds).");
        }
        catch (Exception ex)
        {
            ShowValidation(false, $"The custom sound could not be used: {ex.Message}");
        }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (updates.Available is null) return;
        var answer = System.Windows.MessageBox.Show(
            this,
            $"Upgrade to version {updates.Available.Version} and restart now?",
            "Update available",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes) return;
        await ((App)System.Windows.Application.Current).InstallAvailableUpdateAsync();
    }

    private void Repository_RequestNavigate(
        object sender,
        System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            var process = Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri)
            {
                UseShellExecute = true,
            });
            if (process is null)
                throw new InvalidOperationException("The browser could not be opened.");
            e.Handled = true;
        }
        catch (Exception ex)
        {
            ShowValidation(false, $"The repository could not be opened: {ex.Message}");
            e.Handled = true;
        }
    }

    private void Demo_Click(object sender, RoutedEventArgs e) =>
        ((App)System.Windows.Application.Current).ShowDemoFromWindow();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!((App)System.Windows.Application.Current).IsExiting)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void RenderAccount()
    {
        AccountNameText.Text = coordinator.Account?.DisplayName ?? coordinator.AccountStatus;
        var email = coordinator.Account?.EmailAddress;
        AccountEmailText.Text = email ?? string.Empty;
        AccountEmailText.Visibility = string.IsNullOrWhiteSpace(email)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void RenderUpdateState()
    {
        var installed = updates.CurrentVersion;
        InstalledVersionText.Text = UpdateCoordinator.DisplayVersion(installed);
        AvailableVersionText.Text = updates.IsChecking
            ? "Checking..."
            : !updates.HasChecked
                ? "Not checked"
                : updates.LatestVersion is null
                    ? "No published release"
                    : updates.Available is null
                        ? $"{UpdateCoordinator.DisplayVersion(updates.LatestVersion)} (no upgrade)"
                        : $"{UpdateCoordinator.DisplayVersion(updates.LatestVersion)} (upgrade available)";
        UpdateStatusText.Text = updates.ReadPreviousFailure() ?? updates.Status;
        CheckUpdatesButton.IsEnabled = !updates.IsBusy;
        CheckUpdatesButton.Content = updates.IsChecking
            ? "Checking..."
            : "Check for updates";
        InstallUpdateButton.IsEnabled = updates.Available is not null && !updates.IsBusy;
        InstallUpdateButton.Visibility = updates.Available is null
            ? Visibility.Collapsed
            : Visibility.Visible;
        if (updates.Available is { } available)
        {
            InstallUpdateButton.Content =
                $"Upgrade to {UpdateCoordinator.DisplayVersion(available.Version)}";
        }
    }

    private void ConstrainToWorkArea()
    {
        var maxWidth = Math.Max(1, SystemParameters.WorkArea.Width - 24);
        var maxHeight = Math.Max(1, SystemParameters.WorkArea.Height - 24);
        MaxWidth = maxWidth;
        MaxHeight = maxHeight;
        MinWidth = Math.Min(MinWidth, maxWidth);
        MinHeight = Math.Min(MinHeight, maxHeight);
        Width = Math.Min(Width, maxWidth);
        Height = Math.Min(Height, maxHeight);
    }
}
