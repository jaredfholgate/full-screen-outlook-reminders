using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FullScreenOutlookReminders.Services;

public static class ThemeManager
{
    public static bool SystemUsesLightTheme
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not 0;
        }
    }

    public static void Apply(ResourceDictionary resources, string? selectedTheme)
    {
        var light = Core.ThemePolicy.IsLight(selectedTheme, SystemUsesLightTheme);
        Set(resources, "BackgroundBrush", light ? "#F4F7FB" : "#10131A");
        Set(resources, "SurfaceBrush", light ? "#FFFFFF" : "#1B202C");
        Set(resources, "PrimaryBrush", light ? "#255FCB" : "#7C9BFF");
        Set(resources, "PrimaryHoverBrush", light ? "#194FAE" : "#92AAFF");
        Set(resources, "PrimaryPressedBrush", light ? "#164494" : "#6889F0");
        Set(resources, "ForegroundBrush", light ? "#172033" : "#F7F9FF");
        Set(resources, "ButtonForegroundBrush", "#FFFFFF");
        Set(resources, "MutedBrush", light ? "#53617A" : "#AEB8CC");
        Set(resources, "BorderBrush", light ? "#C9D3E3" : "#30384A");
        Set(resources, "InputBrush", light ? "#FFFFFF" : "#111722");
        Set(resources, "ReminderBackgroundBrush", light ? "#EEF2F8" : "#080B12");
        Set(resources, "ReminderDetailBrush", light ? "#34425A" : "#CFD6E6");
        Set(resources, "SuccessBackgroundBrush", light ? "#EAF7F0" : "#15392D");
        Set(resources, "SuccessBorderBrush", light ? "#56A37D" : "#2D7A5E");
        Set(resources, "SuccessForegroundBrush", light ? "#195D3F" : "#BFEBD8");
        Set(resources, "ErrorBackgroundBrush", light ? "#FDEEEE" : "#4B1D1D");
        Set(resources, "ErrorBorderBrush", light ? "#C84B4B" : "#A63C3C");
        Set(resources, "ErrorForegroundBrush", light ? "#8B2525" : "#FFD0D0");
        Set(resources, "FocusBrush", light ? "#1D5EC9" : "#AFC0FF");
    }

    private static void Set(
        ResourceDictionary resources,
        string key,
        string color) =>
        resources[key] = new SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
}
