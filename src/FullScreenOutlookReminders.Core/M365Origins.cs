namespace FullScreenOutlookReminders.Core;

public static class M365Origins
{
    private static readonly string[] Outlook =
        ["outlook.office.com", "outlook.office365.com", "outlook.cloud.microsoft"];

    private static readonly string[] SignIn =
    [
        "login.microsoftonline.com",
        "login.windows.net",
        "login.microsoft.com",
        "guest.login.microsoft.com",
        "account.live.com",
    ];

    public static bool IsOutlookOrigin(Uri uri) => On(uri, Outlook);

    public static bool MayNavigate(Uri uri) =>
        uri.Scheme == "about" || On(uri, Outlook) || On(uri, SignIn);

    public static string? ApiBaseFor(Uri request, Uri pageOrigin) =>
        On(pageOrigin, Outlook) && On(request, Outlook)
            ? request.GetLeftPart(UriPartial.Authority)
            : null;

    public static bool MayCaptureToken(Uri request, Uri pageOrigin) =>
        ApiBaseFor(request, pageOrigin) is not null;

    public static IReadOnlyList<string> CaptureFilters()
    {
        var filters = new List<string>();
        foreach (var host in Outlook)
        {
            foreach (var path in new[] { "/owa/service.svc*", "/api/v2.0/*", "/search/api/*" })
            {
                filters.Add($"https://{host}{path}");
                filters.Add($"https://*.{host}{path}");
            }
        }
        return filters;
    }

    public static bool IsOutlookWebLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.UserInfo.Length == 0 &&
        IsOutlookOrigin(uri);

    public static string? CalendarItemUrl(
        string? webLink,
        string? eventId,
        string? apiHost)
    {
        if (IsOutlookWebLink(webLink) &&
            Uri.TryCreate(webLink, UriKind.Absolute, out var webUri))
        {
            var linkedId = System.Web.HttpUtility.ParseQueryString(webUri.Query)["itemid"];
            return string.IsNullOrEmpty(linkedId)
                ? webLink
                : CalendarItemUrl(webUri, linkedId);
        }

        return !string.IsNullOrWhiteSpace(eventId) &&
               Uri.TryCreate(apiHost, UriKind.Absolute, out var hostUri) &&
               IsOutlookWebLink(hostUri.GetLeftPart(UriPartial.Authority))
            ? CalendarItemUrl(hostUri, eventId)
            : null;
    }

    private static string CalendarItemUrl(Uri origin, string eventId) =>
        $"{origin.Scheme}://{origin.Host}/calendar/applink/item/{Uri.EscapeDataString(eventId)}";

    private static bool On(Uri uri, string[] hosts) =>
        string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
        hosts.Any(host =>
            uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase) ||
            uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
}
