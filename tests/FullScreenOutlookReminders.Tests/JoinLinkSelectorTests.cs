using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class JoinLinkSelectorTests
{
    [Fact]
    public void Select_PrefersOnlineMeetingUrl()
    {
        var expected = "https://teams.microsoft.com/l/meetup-join/expected";

        var actual = JoinLinkSelector.Select(
            expected,
            "https://zoom.us/j/fallback",
            "https://meet.google.com/fallback",
            null,
            "https://teams.live.com/meet/fallback");

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Select_FindsKnownConferenceUrlInBody()
    {
        var expected = "https://contoso.zoom.us/j/123456?pwd=abc";

        var actual = JoinLinkSelector.Select(null, null, null, null, $"Join here: {expected}.");

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Select_AllowsDirectWebLocation()
    {
        var expected = "https://studio.example.test/room/alpha";

        var actual = JoinLinkSelector.Select(null, null, expected, null, null);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("http://example.test/room")]
    [InlineData("https://outlook.office.com@evil.test/room")]
    public void Select_RejectsUnsafeDirectLocation(string value) =>
        Assert.Null(JoinLinkSelector.Select(null, null, value, null, null));

    [Fact]
    public void Select_RejectsArbitraryStructuredJoinValue()
    {
        var wrapper = "https://evil.test/?next=https://teams.microsoft.com/l/meetup-join/123";

        Assert.Null(JoinLinkSelector.Select(wrapper, null, null, null, null));
    }

    [Theory]
    [InlineData("msteams://teams.microsoft.com/l/meeting/details")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    [InlineData("")]
    public void Select_RejectsNonWebLocations(string value) =>
        Assert.Null(JoinLinkSelector.Select(null, null, value, null, null));
}
