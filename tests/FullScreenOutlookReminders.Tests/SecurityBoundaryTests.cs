using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class SecurityBoundaryTests
{
    [Theory]
    [InlineData("https://outlook.office.com/owa/", true)]
    [InlineData("https://mail.outlook.office.com/api/v2.0/me", true)]
    [InlineData("https://outlook.cloud.microsoft/mail/", true)]
    [InlineData("http://outlook.office.com/mail/", false)]
    [InlineData("https://outlook.office.com.evil.test/mail/", false)]
    [InlineData("https://notoutlook.office.com/mail/", false)]
    public void OutlookOrigins_RequireExactHttpsHost(string url, bool expected) =>
        Assert.Equal(expected, M365Origins.IsOutlookOrigin(new Uri(url)));

    [Fact]
    public void TokenCapture_RequiresTrustedOutlookPageAndRequest()
    {
        var outlook = new Uri("https://outlook.office.com/mail/");
        var api = new Uri("https://outlook.office.com/api/v2.0/me/calendarview");

        Assert.True(M365Origins.MayCaptureToken(api, outlook));
        Assert.False(M365Origins.MayCaptureToken(
            api,
            new Uri("https://login.microsoftonline.com/common/oauth2/authorize")));
        Assert.False(M365Origins.MayCaptureToken(
            new Uri("https://evil.test/api/v2.0/me"),
            outlook));
        Assert.Equal("https://outlook.office.com", M365Origins.ApiBaseFor(api, outlook));
    }

    [Fact]
    public void Navigation_AllowsOnlyOutlookSignInAndAbout()
    {
        Assert.True(M365Origins.MayNavigate(
            new Uri("https://login.microsoftonline.com/common/oauth2/authorize")));
        Assert.True(M365Origins.MayNavigate(new Uri("about:blank")));
        Assert.False(M365Origins.MayNavigate(new Uri("https://example.test/")));
        Assert.False(M365Origins.MayNavigate(new Uri("file:///C:/token.html")));
    }

    [Fact]
    public void CaptureFilters_AreAnchoredToTrustedOutlookHosts()
    {
        Assert.NotEmpty(M365Origins.CaptureFilters());
        Assert.All(
            M365Origins.CaptureFilters(),
            filter => Assert.Contains("outlook.", filter, StringComparison.Ordinal));
        Assert.DoesNotContain(
            M365Origins.CaptureFilters(),
            filter => filter.StartsWith("*", StringComparison.Ordinal));
    }

    [Fact]
    public void Pagination_OnlyFollowsSameTrustedHttpsOrigin()
    {
        var current = new Uri(
            "https://outlook.office.com/api/v2.0/me/calendarview?$skip=0");

        Assert.Equal(
            "https://outlook.office.com/api/v2.0/me/calendarview?$skip=250",
            PagedRequests.Next(
                "/api/v2.0/me/calendarview?$skip=250",
                current));
        Assert.Null(PagedRequests.Next(
            "https://evil.test/api/v2.0/me/calendarview?$skip=250",
            current));
        Assert.Null(PagedRequests.Next(
            "http://outlook.office.com/api/v2.0/me/calendarview?$skip=250",
            current));
        Assert.Null(PagedRequests.Next(
            "https://outlook.cloud.microsoft/api/v2.0/me/calendarview?$skip=250",
            current));
    }

    [Fact]
    public void Redirects_RefuseCrossOriginAndBoundRedirectChains()
    {
        var current = new Uri("https://outlook.office.com/api/v2.0/me/calendarview");

        Assert.NotNull(OutlookHttpBoundary.Redirect(current, "/api/v2.0/me/page2", 0));
        Assert.Null(OutlookHttpBoundary.Redirect(
            current,
            "https://evil.test/api/v2.0/me/page2",
            0));
        Assert.Null(OutlookHttpBoundary.Redirect(current, "/page", 5));
    }

    [Theory]
    [InlineData("https://outlook.office.com/calendar/item/1", true)]
    [InlineData("https://outlook.office365.com/owa/?itemid=abc%2B123&path=/calendar/item", true)]
    [InlineData("https://outlook.cloud.microsoft/calendar/deeplink/read/abc123", true)]
    [InlineData("https://outlook.office365.com@evil.test/calendar/item/1", false)]
    [InlineData("http://outlook.office.com/calendar/item/1", false)]
    [InlineData("https://evil.test/calendar/item/1", false)]
    public void OutlookWebLinks_RequireTrustedHttpsOrigin(
        string url,
        bool expected) =>
        Assert.Equal(expected, M365Origins.IsOutlookWebLink(url));

    [Theory]
    [InlineData(
        "https://outlook.office.com/owa/?itemid=AAMk%2Bab%2Fc%3D&exvsurl=1&path=/calendar/item",
        "ignored-id",
        "https://outlook.office.com",
        "https://outlook.office.com/calendar/applink/item/AAMk%2Bab%2Fc%3D")]
    [InlineData(
        "https://outlook.cloud.microsoft/calendar/deeplink/read/current",
        "ignored-id",
        "https://outlook.office.com",
        "https://outlook.cloud.microsoft/calendar/deeplink/read/current")]
    [InlineData(
        null,
        "occurrence/A+B=",
        "https://outlook.office365.com",
        "https://outlook.office365.com/calendar/applink/item/occurrence%2FA%2BB%3D")]
    [InlineData(
        "https://evil.test/calendar/item/wrong",
        "shared calendar/item",
        "https://subdomain.outlook.office.com",
        "https://subdomain.outlook.office.com/calendar/applink/item/shared%20calendar%2Fitem")]
    public void CalendarItemUrls_PreferTrustedWebLinkThenBuildFromEventId(
        string? webLink,
        string? eventId,
        string? apiHost,
        string? expected) =>
        Assert.Equal(
            expected,
            M365Origins.CalendarItemUrl(webLink, eventId, apiHost));

    [Theory]
    [InlineData(" ", "https://outlook.office.com")]
    [InlineData("event-id", null)]
    [InlineData("event-id", "http://outlook.office.com")]
    [InlineData("event-id", "https://outlook.office.com@evil.test")]
    [InlineData("event-id", "https://evil.test")]
    public void CalendarItemUrls_DoNotBuildFromUntrustedOrMissingInput(
        string? eventId,
        string? apiHost) =>
        Assert.Null(M365Origins.CalendarItemUrl(null, eventId, apiHost));
}
