using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class OutlookCalendarClient
{
    private const string Select =
        "Id,Subject,Start,End,IsAllDay,IsCancelled,ResponseStatus,Location,Organizer,OnlineMeeting,OnlineMeetingUrl,BodyPreview";

    private readonly IOutlookTokenProvider tokens;
    private readonly HttpClient http = new()
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public OutlookCalendarClient(IOutlookTokenProvider tokens) => this.tokens = tokens;

    public async Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken = default)
    {
        var range =
            $"startDateTime={start.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}" +
            $"&endDateTime={end.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}" +
            $"&$top=250&$orderby=Start/DateTime&$select={Select}";
        var next = $"{tokens.Host}/api/v2.0/me/calendarview?{range}";
        var events = new List<CalendarEvent>();
        while (next is not null)
        {
            var json = await GetJsonAsync(next, cancellationToken);
            foreach (var item in json["value"]!.AsArray())
            {
                if (Map(item!) is { } calendarEvent) events.Add(calendarEvent);
            }
            next = (string?)json["@odata.nextLink"];
        }
        return events;
    }

    private async Task<JsonNode> GetJsonAsync(string url, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var authorization = (await tokens.GetTokenAsync()).Split(' ', 2);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue(
                authorization[0],
                authorization.Length > 1 ? authorization[1] : null);
            request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                tokens.Invalidate();
                continue;
            }
            response.EnsureSuccessStatusCode();
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
        }
    }

    internal static CalendarEvent? Map(JsonNode item)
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
                String("BodyPreview")));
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
