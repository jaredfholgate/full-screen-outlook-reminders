using System.Text.RegularExpressions;

namespace FullScreenOutlookReminders.Core;

public static partial class JoinLinkSelector
{
    public static string? Select(
        string? onlineJoinUrl,
        string? onlineMeetingUrl,
        string? location,
        string? locationUri,
        string? bodyPreview)
    {
        foreach (var candidate in new[] { onlineJoinUrl, onlineMeetingUrl })
            if (IsWebUrl(candidate)) return candidate;

        if (IsWebUrl(location)) return location;
        if (IsWebUrl(locationUri)) return locationUri;

        var match = ConferenceUrlRegex().Match($"{location}\n{locationUri}\n{bodyPreview}");
        return match.Success ? match.Value.TrimEnd('.', ',', ')', '>') : null;
    }

    public static bool IsWebUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        !string.IsNullOrWhiteSpace(uri.Host);

    [GeneratedRegex(
        @"https://(?:teams\.microsoft\.com/l/meetup-join|teams\.live\.com/meet|(?:[\w-]+\.)*zoom\.us/(?:j|my|w)/|meet\.google\.com/|(?:[\w-]+\.)*webex\.com/(?:meet|join|[\w.-]+/j\.php)|(?:[\w-]+\.)*gotomeeting\.com/join|(?:[\w-]+\.)*chime\.aws/)[^\s""'<>]*",
        RegexOptions.IgnoreCase)]
    private static partial Regex ConferenceUrlRegex();
}
