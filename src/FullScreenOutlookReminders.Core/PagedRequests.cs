using System.Text.Json;
using System.Text.Json.Nodes;

namespace FullScreenOutlookReminders.Core;

public static class PagedRequests
{
    public static string? Next(
        JsonNode? page,
        Uri requestUrl,
        int collected,
        int maxItems)
    {
        if (collected >= maxItems) return null;
        var nextLink = page is JsonObject value &&
                       value["@odata.nextLink"] is { } node &&
                       node.GetValueKind() == JsonValueKind.String
            ? node.GetValue<string>()
            : null;
        return Next(nextLink, requestUrl);
    }

    public static string? Next(string? nextLink, Uri requestUrl)
    {
        if (string.IsNullOrWhiteSpace(nextLink) ||
            !Uri.TryCreate(requestUrl, nextLink, out var next) ||
            !OutlookHttpBoundary.IsSameOrigin(next, requestUrl))
        {
            return null;
        }
        return next.AbsoluteUri;
    }
}

public static class OutlookHttpBoundary
{
    public static bool IsSameOrigin(Uri candidate, Uri origin) =>
        M365Origins.IsOutlookOrigin(candidate) &&
        M365Origins.IsOutlookOrigin(origin) &&
        candidate.Scheme == Uri.UriSchemeHttps &&
        candidate.UserInfo.Length == 0 &&
        string.Equals(
            candidate.Authority,
            origin.Authority,
            StringComparison.OrdinalIgnoreCase);

    public static Uri? Redirect(Uri current, string? location, int followed)
    {
        if (followed >= 5 ||
            string.IsNullOrWhiteSpace(location) ||
            !Uri.TryCreate(current, location, out var next) ||
            !IsSameOrigin(next, current))
        {
            return null;
        }
        return next;
    }
}
