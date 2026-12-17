using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class OutlookCalendarClient
{
    private const int MaxEvents = 2000;
    private static readonly TimeSpan CategoryLookupTimeout =
        TimeSpan.FromSeconds(3);
    private const string Select =
        "Id,Subject,Start,End,IsAllDay,IsCancelled,IsOrganizer,ResponseStatus,Location,Organizer,OnlineMeeting,OnlineMeetingUrl,BodyPreview,WebLink,Categories";

    private readonly IOutlookTokenProvider tokens;
    private readonly HttpClient http;

    public OutlookCalendarClient(
        IOutlookTokenProvider tokens,
        HttpClient? client = null)
    {
        this.tokens = tokens;
        http = client ?? new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
        })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
    }

    public async Task<CalendarFetchResult> GetEventsAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        IReadOnlyList<OutlookCalendarInfo> calendars,
        IReadOnlyCollection<string> selectedCalendarIds,
        CancellationToken cancellationToken = default)
    {
        var range =
            $"startDateTime={start.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}" +
            $"&endDateTime={end.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}" +
            $"&$top=250&$orderby=Start/DateTime&$select={Select}";
        if (!Uri.TryCreate(tokens.Host, UriKind.Absolute, out var apiHost) ||
            !M365Origins.IsOutlookOrigin(apiHost))
        {
            throw new InvalidDataException("Outlook returned an unsupported API origin.");
        }
        var categoryColors = await GetCategoryColorsAsync(
            apiHost,
            cancellationToken);
        var defaultCalendar = calendars.FirstOrDefault(calendar => calendar.IsDefault);
        var events = new List<CalendarEvent>();
        events.AddRange(await GetCalendarEventsAsync(
            $"{apiHost.GetLeftPart(UriPartial.Authority)}/api/v2.0/me/calendarview?{range}",
            calendarId: null,
            calendarName: null,
            calendarColor: defaultCalendar?.Color,
            categoryColors,
            cancellationToken));
        var defaultId = defaultCalendar?.Id;
        var failures = new List<string>();
        foreach (var calendarId in selectedCalendarIds
                     .Where(id => !string.Equals(id, defaultId, StringComparison.Ordinal))
                     .Distinct(StringComparer.Ordinal))
        {
            var calendar = calendars.FirstOrDefault(item =>
                item.Id.Equals(calendarId, StringComparison.Ordinal));
            try
            {
                events.AddRange(await GetCalendarEventsAsync(
                    $"{apiHost.GetLeftPart(UriPartial.Authority)}/api/v2.0/me/calendars/{Uri.EscapeDataString(calendarId)}/calendarview?{range}",
                    calendarId,
                    calendar?.Name ?? "Selected calendar",
                    calendar?.Color,
                    categoryColors,
                    cancellationToken));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                failures.Add(calendar?.Name ?? calendarId);
            }
        }
        return new CalendarFetchResult(events, failures);
    }

    public async Task<IReadOnlyList<OutlookCalendarInfo>> GetCalendarsAsync(
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(tokens.Host, UriKind.Absolute, out var apiHost) ||
            !M365Origins.IsOutlookOrigin(apiHost))
        {
            throw new InvalidDataException("Outlook returned an unsupported API origin.");
        }
        string? next =
            $"{apiHost.GetLeftPart(UriPartial.Authority)}/api/v2.0/me/calendars?$top=100&$select=Id,Name,IsDefaultCalendar,Owner,Color";
        var calendars = new List<OutlookCalendarInfo>();
        while (next is not null)
        {
            var result = await GetJsonAsync(new Uri(next), cancellationToken);
            var json = result.Json;
            foreach (var item in json["value"]!.AsArray())
            {
                if (MapCalendar(item!) is { } calendar) calendars.Add(calendar);
            }
            next = PagedRequests.Next(json, result.Url, calendars.Count, 100);
        }
        return calendars;
    }

    public async Task<OutlookAccountInfo> GetAccountAsync(
        CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(tokens.Host, UriKind.Absolute, out var apiHost) ||
            !M365Origins.IsOutlookOrigin(apiHost))
        {
            throw new InvalidDataException("Outlook returned an unsupported API origin.");
        }
        var result = await GetJsonAsync(
            new Uri(
                $"{apiHost.GetLeftPart(UriPartial.Authority)}" +
                "/api/v2.0/me?$select=DisplayName,EmailAddress"),
            cancellationToken);
        var displayName = result.Json["DisplayName"]?.GetValue<string>()?.Trim();
        var emailAddress = result.Json["EmailAddress"]?.GetValue<string>()?.Trim();
        if (string.IsNullOrWhiteSpace(displayName) &&
            string.IsNullOrWhiteSpace(emailAddress))
        {
            throw new InvalidDataException("Outlook did not return the signed-in account.");
        }
        return new OutlookAccountInfo(
            string.IsNullOrWhiteSpace(displayName) ? emailAddress! : displayName,
            emailAddress ?? string.Empty);
    }

    private async Task<IReadOnlyList<CalendarEvent>> GetCalendarEventsAsync(
        string startUrl,
        string? calendarId,
        string? calendarName,
        string? calendarColor,
        IReadOnlyDictionary<string, string> categoryColors,
        CancellationToken cancellationToken)
    {
        string? next = startUrl;
        var events = new List<CalendarEvent>();
        while (next is not null)
        {
            var result = await GetJsonAsync(new Uri(next), cancellationToken);
            var json = result.Json;
            foreach (var item in json["value"]!.AsArray())
            {
                if (Map(item!, tokens.Host, categoryColors) is { } calendarEvent)
                {
                    events.Add(calendarEvent with
                    {
                        CalendarId = calendarId,
                        CalendarName = calendarName,
                        CalendarColor = calendarColor,
                    });
                }
            }
            next = PagedRequests.Next(json, result.Url, events.Count, MaxEvents);
        }
        return events;
    }

    private async Task<IReadOnlyDictionary<string, string>>
        GetCategoryColorsAsync(
            Uri apiHost,
            CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
            timeout.CancelAfter(CategoryLookupTimeout);
            var result = await GetJsonAsync(
                    new Uri(
                        apiHost.GetLeftPart(UriPartial.Authority) +
                        "/api/v2.0/me/MasterCategories"),
                    timeout.Token);
            if (result.Json["value"] is not JsonArray values)
            {
                return new Dictionary<string, string>();
            }
            var categories = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var value in values)
            {
                var displayName = value?["DisplayName"]?
                    .GetValue<string>();
                var color = value?["Color"]?
                    .GetValue<string>();
                if (!string.IsNullOrWhiteSpace(displayName) &&
                    !string.IsNullOrWhiteSpace(color))
                {
                    categories[displayName] = color;
                }
            }
            return categories;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is OperationCanceledException or
            HttpRequestException or
            JsonException or
            InvalidDataException or
            InvalidOperationException)
        {
            return new Dictionary<string, string>();
        }
    }

    private async Task<(JsonNode Json, Uri Url)> GetJsonAsync(
        Uri url,
        CancellationToken cancellationToken)
    {
        for (var authAttempt = 0; ; authAttempt++)
        {
            var authorization = (await tokens.GetTokenAsync()).Split(' ', 2);
            var current = url;
            for (var redirectCount = 0; ; redirectCount++)
            {
                if (!OutlookHttpBoundary.IsSameOrigin(current, url))
                    throw new InvalidDataException("Outlook refused a cross-origin request.");
                var response = await TransientHttpRetryPolicy.SendAsync(
                    async token =>
                    {
                        using var request =
                            new HttpRequestMessage(HttpMethod.Get, current);
                        request.Headers.Authorization = new AuthenticationHeaderValue(
                            authorization[0],
                            authorization.Length > 1 ? authorization[1] : null);
                        request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
                        return await http.SendAsync(
                            request,
                            HttpCompletionOption.ResponseHeadersRead,
                            token);
                    },
                    cancellationToken);
                using (response)
                {
                    if (response.StatusCode == HttpStatusCode.Unauthorized && authAttempt == 0)
                    {
                        tokens.Invalidate();
                        break;
                    }
                    if (IsRedirect(response.StatusCode))
                    {
                        var redirect = OutlookHttpBoundary.Redirect(
                            current,
                            response.Headers.Location?.OriginalString,
                            redirectCount);
                        if (redirect is null)
                            throw new InvalidDataException("Outlook refused an unsafe redirect.");
                        current = redirect;
                        continue;
                    }
                    response.EnsureSuccessStatusCode();
                    var json = JsonNode.Parse(
                        await response.Content.ReadAsStringAsync(cancellationToken)) ??
                        throw new JsonException("Outlook returned an empty JSON result.");
                    return (json, current);
                }
            }
        }
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is
            HttpStatusCode.Moved or
            HttpStatusCode.Redirect or
            HttpStatusCode.RedirectMethod or
            HttpStatusCode.TemporaryRedirect or
            (HttpStatusCode)308;

    internal static CalendarEvent? Map(
        JsonNode item,
        string? apiHost = null,
        IReadOnlyDictionary<string, string>? categoryColors = null)
    {
        string? String(params string[] path)
        {
            JsonNode? node = item;
            foreach (var segment in path)
            {
                node = node?[segment];
                if (node is null) return null;
            }
            return node.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? node.GetValue<string>()
                : null;
        }

        var id = String("Id");
        var start = ParseUtc(String("Start", "DateTime"));
        var end = ParseUtc(String("End", "DateTime"));
        if (id is null || start is null || end is null) return null;

        return new CalendarEvent(
            id,
            String("Subject") ?? "(No title)",
            start.Value,
            end.Value,
            item["IsAllDay"]?.GetValue<bool>() ?? false,
            item["IsCancelled"]?.GetValue<bool>() ?? false,
            String("ResponseStatus", "Response") ?? "None",
            String("Location", "DisplayName"),
            String("Organizer", "EmailAddress", "Name"),
            JoinLinkSelector.Select(
                String("OnlineMeeting", "JoinUrl"),
                String("OnlineMeetingUrl"),
                String("Location", "DisplayName"),
                String("Location", "LocationUri"),
                String("BodyPreview")),
            M365Origins.CalendarItemUrl(String("WebLink"), id, apiHost),
            item["IsOrganizer"]?.GetValue<bool>() ?? false,
            CategoryColor: OutlookCategoryPolicy.ResolveColor(
                Strings(item["Categories"]),
                categoryColors));

        static string[] Strings(JsonNode? node) =>
            node is JsonArray values
                ? values
                    .Where(value => value?.GetValueKind() == JsonValueKind.String)
                    .Select(value => value!.GetValue<string>())
                    .ToArray()
                : [];
    }

    private static OutlookCalendarInfo? MapCalendar(JsonNode item)
    {
        string? String(params string[] path)
        {
            JsonNode? node = item;
            foreach (var segment in path)
            {
                node = node?[segment];
                if (node is null) return null;
            }
            return node.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? node.GetValue<string>()
                : null;
        }
        var id = String("Id");
        return id is null
            ? null
            : new OutlookCalendarInfo(
                id,
                String("Name") ?? "Calendar",
                item["IsDefaultCalendar"]?.GetValue<bool>() ?? false,
                String("Owner", "Address"),
                String("Color"));
    }

    private static DateTimeOffset? ParseUtc(string? value)
    {
        if (!DateTimeOffset.TryParse(
                value,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal |
                System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var result))
        {
            return null;
        }
        return result;
    }
}
