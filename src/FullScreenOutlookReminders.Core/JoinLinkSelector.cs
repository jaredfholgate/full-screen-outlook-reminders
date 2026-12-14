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
            if (SanitizeJoinUrl(candidate) is { } structured) return structured;

        return FindJoinUrl(location) ??
               FindLocationUrl(location) ??
               FindLocationUrl(locationUri) ??
               FindJoinUrl(bodyPreview);
    }

    public static bool IsWebUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.UserInfo.Length == 0 &&
        !string.IsNullOrWhiteSpace(uri.Host);

    public static string? SanitizeJoinUrl(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return null;
        var trimmed = candidate.Trim();
        var match = ConferenceUrlRegex().Match(trimmed);
        return match.Success &&
               match.Index == 0 &&
               match.Length == trimmed.Length &&
               IsWebUrl(trimmed)
            ? trimmed
            : null;
    }

    private static string? FindJoinUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = ConferenceUrlRegex().Match(text);
        var candidate = match.Success
            ? match.Value.TrimEnd('.', ',', ')', '>')
            : null;
        return IsWebUrl(candidate) ? candidate : null;
    }

    private static string? FindLocationUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = LocationUrlRegex().Match(text);
        var candidate = match.Success
            ? match.Value.TrimEnd('.', ',', ')', '>', ';', ':')
            : null;
        return IsWebUrl(candidate) ? candidate : null;
    }

    [GeneratedRegex(
        @"https://(?:teams\.microsoft\.com/l/meetup-join|teams\.live\.com/meet|(?:[\w-]+\.)*zoom\.us/(?:j|my|w)/|meet\.google\.com/|(?:[\w-]+\.)*webex\.com/(?:meet|join|[\w.-]+/j\.php)|(?:[\w-]+\.)*gotomeeting\.com/join|(?:[\w-]+\.)*chime\.aws/)[^\s""'<>]*",
        RegexOptions.IgnoreCase)]
    private static partial Regex ConferenceUrlRegex();

    [GeneratedRegex(@"https://[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex LocationUrlRegex();
}
