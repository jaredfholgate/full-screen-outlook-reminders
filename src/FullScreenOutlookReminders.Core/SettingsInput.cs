using System.Globalization;

namespace FullScreenOutlookReminders.Core;

public static class SettingsInput
{
    public static bool TryReadDurationSeconds(
        string? input,
        bool inSeconds,
        bool allowZero,
        CultureInfo culture,
        out int seconds)
    {
        seconds = 0;
        var minimum = allowZero ? 0 : 1;
        if (inSeconds)
        {
            return int.TryParse(
                       input,
                       NumberStyles.Integer,
                       culture,
                       out seconds) &&
                   seconds >= minimum &&
                   seconds <= 3600;
        }
        if (!decimal.TryParse(
                input,
                NumberStyles.Number,
                culture,
                out var minutes) ||
            minutes < 0 ||
            minutes > 60)
        {
            return false;
        }
        var exactSeconds = minutes * 60m;
        if (decimal.Truncate(exactSeconds) != exactSeconds ||
            exactSeconds < minimum ||
            exactSeconds > 3600)
        {
            return false;
        }
        seconds = (int)exactSeconds;
        return true;
    }

    public static bool TryReadBoundedInteger(
        string? input,
        int minimum,
        int maximum,
        CultureInfo culture,
        out int value) =>
        int.TryParse(input, NumberStyles.Integer, culture, out value) &&
        value >= minimum &&
        value <= maximum;
}
