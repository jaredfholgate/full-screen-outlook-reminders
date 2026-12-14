namespace FullScreenOutlookReminders.Core;

public static class ThemePolicy
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static string Normalize(string? value) =>
        value?.Equals(Light, StringComparison.OrdinalIgnoreCase) == true ? Light :
        value?.Equals(Dark, StringComparison.OrdinalIgnoreCase) == true ? Dark :
        System;

    public static bool IsLight(string? value, bool systemIsLight) =>
        Normalize(value) switch
        {
            Light => true,
            Dark => false,
            _ => systemIsLight,
        };
}
