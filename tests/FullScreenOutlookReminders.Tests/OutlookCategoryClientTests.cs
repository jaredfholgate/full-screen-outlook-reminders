using System.Net;
using System.Text;
using FullScreenOutlookReminders.Core;
using FullScreenOutlookReminders.Services;

namespace FullScreenOutlookReminders.Tests;

public sealed class OutlookCategoryClientTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GetEvents_ResolvesCategoryThenFetchesCalendar()
    {
        var handler = new CategoryHandler(
            """{"value":[{"DisplayName":"Travel","Color":"Preset7"}]}""");
        var client = new OutlookCalendarClient(
            new StaticTokenProvider(),
            new HttpClient(handler));

        var result = await client.GetEventsAsync(
            Start,
            Start.AddHours(1),
            [
                new OutlookCalendarInfo(
                    "primary",
                    "Calendar",
                    true,
                    null,
                    "LightBlue"),
            ],
            []);

        var meeting = Assert.Single(result.Events);
        Assert.Equal("#0078D7", meeting.CategoryColor);
        Assert.Equal("LightBlue", meeting.CalendarColor);
        Assert.Equal(2, handler.Paths.Count);
        Assert.Contains("/api/v2.0/me/MasterCategories", handler.Paths);
        Assert.Contains("/api/v2.0/me/calendarview", handler.Paths);
        Assert.Contains("Categories", handler.CalendarQuery);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"value":null}""")]
    [InlineData("""{"unexpected":[]}""")]
    public async Task GetEvents_MalformedCategoryResponseStillFetchesCalendar(
        string categoryJson)
    {
        var handler = new CategoryHandler(categoryJson);
        var client = new OutlookCalendarClient(
            new StaticTokenProvider(),
            new HttpClient(handler));

        var result = await client.GetEventsAsync(
            Start,
            Start.AddHours(1),
            [],
            []);

        var meeting = Assert.Single(result.Events);
        Assert.Null(meeting.CategoryColor);
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task GetEvents_CategoryTimeoutStillFetchesCalendar()
    {
        var handler = new CategoryHandler(waitForCancellation: true);
        var client = new OutlookCalendarClient(
            new StaticTokenProvider(),
            new HttpClient(handler));

        var result = await client.GetEventsAsync(
            Start,
            Start.AddHours(1),
            [],
            []);

        Assert.Single(result.Events);
        Assert.Equal(2, handler.Paths.Count);
    }

    [Fact]
    public async Task GetEvents_CallerCancellationIsNotSwallowed()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var client = new OutlookCalendarClient(
            new StaticTokenProvider(),
            new HttpClient(new CategoryHandler(
                waitForCancellation: true)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GetEventsAsync(
                Start,
                Start.AddHours(1),
                [],
                [],
                cancellation.Token));
    }

    private sealed class StaticTokenProvider : IOutlookTokenProvider
    {
        public string Host => "https://outlook.office.com";
        public Task<string> GetTokenAsync() =>
            Task.FromResult("Bearer token");
        public void Invalidate() { }
        public void Dispose() { }
    }

    private sealed class CategoryHandler(
        string? categoryJson = null,
        bool waitForCancellation = false) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public string? CalendarQuery { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (path.EndsWith(
                    "/MasterCategories",
                    StringComparison.Ordinal))
            {
                if (waitForCancellation)
                {
                    await Task.Delay(
                        Timeout.InfiniteTimeSpan,
                        cancellationToken);
                }
                return Json(categoryJson ?? """{"value":[]}""");
            }
            CalendarQuery = request.RequestUri.Query;
            return Json(
                """
                {"value":[{
                  "Id":"meeting",
                  "Subject":"Trip planning",
                  "Start":{"DateTime":"2026-12-17T09:15:00.0000000"},
                  "End":{"DateTime":"2026-12-17T09:45:00.0000000"},
                  "Categories":["Travel"]
                }]}
                """);
        }

        private static HttpResponseMessage Json(string content) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    content,
                    Encoding.UTF8,
                    "application/json"),
            };
    }
}
