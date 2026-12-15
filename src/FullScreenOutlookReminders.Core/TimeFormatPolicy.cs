using System.Globalization;

namespace FullScreenOutlookReminders.Core;

public static class TimeFormatPolicy
{
    public const string TwentyFourHour = "24Hour";
    public const string TwelveHour = "12Hour";

    public static string Normalize(string? value) =>
        value?.ToUpperInvariant() switch
        {
            "12" or "12H" or "12HOUR" or "TWELVEHOUR" => TwelveHour,
            _ => TwentyFourHour,
        };

    public static string FormatTime(
        DateTimeOffset value,
        string? clockFormat,
        CultureInfo? culture = null) =>
        value.ToString(
            Normalize(clockFormat) == TwelveHour ? "h:mm tt" : "HH:mm",
            culture ?? CultureInfo.CurrentCulture);
}
