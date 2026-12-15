using System.Globalization;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class TimeFormatTests
{
    private static readonly CultureInfo English =
        CultureInfo.GetCultureInfo("en-US");

    [Theory]
    [InlineData(0, 5, "00:05")]
    [InlineData(12, 0, "12:00")]
    [InlineData(13, 5, "13:05")]
    public void TwentyFourHourFormatUsesExplicitHours(
        int hour,
        int minute,
        string expected)
    {
        var value = new DateTimeOffset(
            2026,
            7,
            14,
            hour,
            minute,
            0,
            TimeSpan.Zero);

        Assert.Equal(
            expected,
            TimeFormatPolicy.FormatTime(
                value,
                TimeFormatPolicy.TwentyFourHour,
                English));
    }

    [Theory]
    [InlineData(0, 5, "12:05 AM")]
    [InlineData(12, 0, "12:00 PM")]
    [InlineData(13, 5, "1:05 PM")]
    public void TwelveHourFormatUsesCultureDesignators(
        int hour,
        int minute,
        string expected)
    {
        var value = new DateTimeOffset(
            2026,
            7,
            14,
            hour,
            minute,
            0,
            TimeSpan.Zero);

        Assert.Equal(
            expected,
            TimeFormatPolicy.FormatTime(
                value,
                TimeFormatPolicy.TwelveHour,
                English));
    }

    [Theory]
    [InlineData(null, TimeFormatPolicy.TwentyFourHour)]
    [InlineData("", TimeFormatPolicy.TwentyFourHour)]
    [InlineData("24Hour", TimeFormatPolicy.TwentyFourHour)]
    [InlineData("12Hour", TimeFormatPolicy.TwelveHour)]
    [InlineData("12H", TimeFormatPolicy.TwelveHour)]
    public void MissingAndLegacyClockValuesNormalize(
        string? value,
        string expected) =>
        Assert.Equal(expected, TimeFormatPolicy.Normalize(value));

    [Fact]
    public void TrayAndTooltipUseSelectedFormat()
    {
        var local = new DateTime(
            2026,
            7,
            14,
            13,
            5,
            0);
        var value = new DateTimeOffset(
            local,
            TimeZoneInfo.Local.GetUtcOffset(local));
        var meeting = new CalendarEvent(
            "meeting",
            "Project review",
            value,
            value.AddHours(1),
            false,
            false,
            "Accepted",
            null,
            null,
            null);

        var label = MeetingPrivacy.TrayLabel(
            meeting,
            privacyMode: false,
            clockFormat: TimeFormatPolicy.TwelveHour);
        var tooltip = MeetingPrivacy.Tooltip(
            meeting,
            privacyMode: false,
            revealed: true,
            clockFormat: TimeFormatPolicy.TwelveHour);

        Assert.Contains("1:05 PM", label);
        Assert.Contains("1:05 PM", tooltip);
    }

    [Fact]
    public void InProgressTrayLabelIsAccessibleAndPrivacySafe()
    {
        var meeting = new CalendarEvent(
            "meeting",
            "Confidential review",
            DateTimeOffset.Now,
            DateTimeOffset.Now.AddMinutes(30),
            false,
            false,
            "Accepted",
            null,
            null,
            null);

        var label = MeetingPrivacy.TrayLabel(
            meeting,
            privacyMode: true,
            inProgress: true);

        Assert.StartsWith("In progress", label);
        Assert.DoesNotContain("Confidential", label);
    }

    [Fact]
    public void PauseStatusUsesSelectedFormat()
    {
        var now = DateTimeOffset.Now;
        var settings = new AppSettings
        {
            PauseUntil = new DateTimeOffset(
                now.Year,
                now.Month,
                now.Day,
                13,
                5,
                0,
                now.Offset).AddDays(
                now.Hour > 13 || now.Hour == 13 && now.Minute >= 5 ? 1 : 0),
            ClockFormat = TimeFormatPolicy.TwelveHour,
        };

        Assert.Contains(
            "1:05 PM",
            PausePolicy.Status(settings, now, settings.ClockFormat));
    }
}
