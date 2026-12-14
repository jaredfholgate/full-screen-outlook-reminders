using System.ComponentModel;
using System.Windows;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders;

public partial class MainWindow : Window
{
    private readonly CalendarReminderCoordinator coordinator;
    private readonly WindowsStartupRegistration startup;

    public MainWindow(
        CalendarReminderCoordinator coordinator,
        WindowsStartupRegistration startup)
    {
        InitializeComponent();
        this.coordinator = coordinator;
        this.startup = startup;
        LoadSettings();
        StatusText.Text = coordinator.Status;
        coordinator.StatusChanged += message => StatusText.Text = message;
    }

    private void LoadSettings()
    {
        LeadMinutesTextBox.Text = coordinator.Settings.LeadMinutes.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        StartWithWindowsCheckBox.IsChecked = coordinator.Settings.StartWithWindows;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ValidationText.Text = string.Empty;
        if (!int.TryParse(
                LeadMinutesTextBox.Text,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.CurrentCulture,
                out var leadMinutes) ||
            leadMinutes is < 0 or > 60)
        {
            ValidationText.Text = "Enter a lead time from 0 to 60 minutes.";
            return;
        }

        try
        {
            var settings = new AppSettings
            {
                LeadMinutes = leadMinutes,
                StartWithWindows = StartWithWindowsCheckBox.IsChecked == true,
            };
            await coordinator.UpdateSettingsAsync(settings);
            startup.SetEnabled(settings.StartWithWindows);
            ValidationText.Text = "Saved.";
        }
        catch (Exception ex)
        {
            ValidationText.Text = $"Could not save settings: {ex.Message}";
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await coordinator.RefreshAsync();

    private async void SignIn_Click(object sender, RoutedEventArgs e) =>
        await coordinator.SignInAsync();

    private async void SwitchAccount_Click(object sender, RoutedEventArgs e) =>
        await coordinator.SwitchAccountAsync();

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
}
