using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class UpdateClientTests
{
    [Fact]
    public void Parse_SelectsNewReleaseAssets()
    {
        var update = GitHubUpdateClient.Parse(ReleaseJson("v1.2.3"), new Version(1, 2, 2));

        Assert.NotNull(update);
        Assert.Equal(new Version(1, 2, 3), update.Version);
        Assert.EndsWith(
            GitHubUpdateClient.ExecutableAsset,
            update.Executable.AbsolutePath,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ReturnsNullForCurrentVersion()
    {
        Assert.Null(GitHubUpdateClient.Parse(ReleaseJson("v1.2.3"), new Version(1, 2, 3)));
    }

    [Fact]
    public async Task CheckAsync_NoPublishedReleaseAfterConfirmedRepository()
    {
        using var http = new HttpClient(new ResponseHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/releases/latest", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK)));

        var result = await new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3));

        Assert.Null(result.LatestVersion);
        Assert.Null(result.Available);
    }

    [Fact]
    public async Task CheckAsync_DoesNotTreatMissingRepositoryAsNoRelease()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3)));

        Assert.Contains("missing or inaccessible", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckAsync_ReturnsLatestVersionWhenAlreadyCurrent()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(ReleaseJson("v1.2.3")),
            }));

        var result = await new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3, 0));

        Assert.Equal(new Version(1, 2, 3), result.LatestVersion);
        Assert.Null(result.Available);
    }

    [Fact]
    public async Task CheckAsync_ReportsUpstreamFailure()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3)));

        Assert.Contains("503", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsUnexpectedAssetHost()
    {
        var json = ReleaseJson("v1.2.3").Replace(
            "https://github.com/jaredfholgate/full-screen-outlook-reminders/releases/download/",
            "https://example.test/jaredfholgate/full-screen-outlook-reminders/releases/download/",
            StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(
            () => GitHubUpdateClient.Parse(json, new Version(1, 2, 2)));
    }

    [Fact]
    public void Parse_RejectsReleaseMissingRequiredAsset()
    {
        var release = JsonNode.Parse(ReleaseJson("v1.2.3"))!;
        release["assets"]!.AsArray().RemoveAt(1);

        var error = Assert.Throws<InvalidDataException>(
            () => GitHubUpdateClient.Parse(release.ToJsonString(), new Version(1, 2, 2)));
        Assert.Contains(GitHubUpdateClient.NoticeAsset, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StageAsync_VerifiesAllDownloadedFiles()
    {
        var executable = Encoding.UTF8.GetBytes("new executable");
        var notice = Encoding.UTF8.GetBytes("MIT notice");
        var manifest = string.Join(
            "\n",
            $"{Hash(executable)}  {GitHubUpdateClient.ExecutableAsset}",
            $"{Hash(notice)}  {GitHubUpdateClient.NoticeAsset}");
        var responses = new Dictionary<string, byte[]>
        {
            [Download(GitHubUpdateClient.ExecutableAsset)] = executable,
            [Download(GitHubUpdateClient.NoticeAsset)] = notice,
            [Download(GitHubUpdateClient.ChecksumAsset)] = Encoding.UTF8.GetBytes(manifest),
        };
        using var http = new HttpClient(new StaticHandler(responses));
        var client = new GitHubUpdateClient(http);
        var update = GitHubUpdateClient.Parse(ReleaseJson("v1.2.3"), new Version(1, 2, 2))!;
        var root = NewDirectory();
        try
        {
            var staged = await client.StageAsync(update, root);

            Assert.Equal(executable, await File.ReadAllBytesAsync(staged.ExecutablePath));
            Assert.Equal(notice, await File.ReadAllBytesAsync(staged.NoticePath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task StageAsync_RemovesStagingOnChecksumFailure()
    {
        var responses = new Dictionary<string, byte[]>
        {
            [Download(GitHubUpdateClient.ExecutableAsset)] = Encoding.UTF8.GetBytes("tampered"),
            [Download(GitHubUpdateClient.NoticeAsset)] = Encoding.UTF8.GetBytes("MIT"),
            [Download(GitHubUpdateClient.ChecksumAsset)] = Encoding.UTF8.GetBytes(
                $"{new string('0', 64)}  {GitHubUpdateClient.ExecutableAsset}\n" +
                $"{Hash(Encoding.UTF8.GetBytes("MIT"))}  {GitHubUpdateClient.NoticeAsset}"),
        };
        using var http = new HttpClient(new StaticHandler(responses));
        var client = new GitHubUpdateClient(http);
        var root = NewDirectory();
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                client.StageAsync(
                    GitHubUpdateClient.Parse(ReleaseJson("v1.2.3"), new Version(1, 2, 2))!,
                    root));
            Assert.Empty(Directory.EnumerateDirectories(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string ReleaseJson(string tag)
    {
        var url = $"https://github.com/jaredfholgate/full-screen-outlook-reminders/releases/download/{tag}";
        return $$"""
            {
              "tag_name": "{{tag}}",
              "html_url": "https://github.com/jaredfholgate/full-screen-outlook-reminders/releases/tag/{{tag}}",
              "assets": [
                { "name": "{{GitHubUpdateClient.ExecutableAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.ExecutableAsset}}" },
                { "name": "{{GitHubUpdateClient.NoticeAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.NoticeAsset}}" },
                { "name": "{{GitHubUpdateClient.ChecksumAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.ChecksumAsset}}" }
              ]
            }
            """;
    }

    private static string Download(string asset) =>
        $"https://github.com/jaredfholgate/full-screen-outlook-reminders/releases/download/v1.2.3/{asset}";

    private static string Hash(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content));

    private static string NewDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "outlook-update-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class StaticHandler(IReadOnlyDictionary<string, byte[]> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (!responses.TryGetValue(request.RequestUri!.AbsoluteUri, out var content))
                throw new InvalidOperationException($"Unexpected request to {request.RequestUri}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(content),
                RequestMessage = request,
            });
        }
    }

    private sealed class ResponseHandler(Func<HttpRequestMessage, HttpResponseMessage> response)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var result = response(request);
            result.RequestMessage = request;
            return Task.FromResult(result);
        }
    }
}
