using System.Net;
using System.IO.Compression;
using System.Runtime.InteropServices;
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

    [Theory]
    [InlineData(Architecture.X64, "win-x64")]
    [InlineData(Architecture.Arm64, "win-arm64")]
    public void Parse_SelectsNativeArchitectureArchive(
        Architecture architecture,
        string runtimeIdentifier)
    {
        var update = GitHubUpdateClient.Parse(
            ReleaseJson("v1.2.3", includeArchives: true),
            new Version(1, 2, 2),
            architecture);

        Assert.NotNull(update);
        Assert.NotNull(update.Archive);
        Assert.EndsWith(
            $"IntoFocus-{runtimeIdentifier}.zip",
            update.Archive.AbsolutePath,
            StringComparison.Ordinal);
        Assert.EndsWith(
            GitHubUpdateClient.ExecutableAsset,
            update.Executable.AbsolutePath,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_X64SupportsRawAssetFallback()
    {
        var update = GitHubUpdateClient.Parse(
            ReleaseJson("v1.2.3"),
            new Version(1, 2, 2),
            Architecture.X64);

        Assert.NotNull(update);
        Assert.Null(update.Archive);
        Assert.EndsWith(
            GitHubUpdateClient.ExecutableAsset,
            update.Executable.AbsolutePath,
            StringComparison.Ordinal);
        Assert.EndsWith(
            GitHubUpdateClient.NoticeAsset,
            update.Notice.AbsolutePath,
            StringComparison.Ordinal);
        Assert.EndsWith(
            GitHubUpdateClient.ChecksumAsset,
            update.Checksums.AbsolutePath,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_Arm64RejectsReleaseWithoutArm64Package()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            GitHubUpdateClient.Parse(
                ReleaseJson("v1.2.3"),
                new Version(1, 2, 2),
                Architecture.Arm64));

        Assert.Contains("win-arm64.zip", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_ArchiveStillRequiresRawX64Assets()
    {
        var release = JsonNode.Parse(ReleaseJson(
            "v1.2.3",
            includeArchives: true))!;
        release["assets"]!.AsArray().RemoveAt(0);

        Assert.Throws<InvalidDataException>(() =>
            GitHubUpdateClient.Parse(
                release.ToJsonString(),
                new Version(1, 2, 2),
                Architecture.X64));
    }

    [Fact]
    public void UpdateArchitecture_RejectsUnsupportedOperatingSystems()
    {
        Assert.Throws<PlatformNotSupportedException>(
            () => UpdateArchitecture.RuntimeIdentifier(Architecture.X86));
    }

    [Fact]
    public void Parse_ReturnsNullForCurrentVersion()
    {
        Assert.Null(GitHubUpdateClient.Parse(ReleaseJson("v1.2.3"), new Version(1, 2, 3)));
    }

    [Fact]
    public async Task CheckAsync_NoPublishedReleaseUsesOnlyTrustedWebEndpoint()
    {
        var requests = 0;
        using var http = new HttpClient(new ResponseHandler(request =>
        {
            requests++;
            Assert.Equal(Uri.UriSchemeHttps, request.RequestUri!.Scheme);
            Assert.Equal("github.com", request.RequestUri.Host);
            return request.RequestUri!.AbsolutePath.EndsWith(
                "/releases/latest",
                StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK);
        }));

        var result = await new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3));

        Assert.Null(result.LatestVersion);
        Assert.Null(result.Available);
        Assert.Equal(2, requests);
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
    public async Task CheckAsync_RejectsRedirectWithoutLocation()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Found)));

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3)));

        Assert.Contains("missing a location", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckAsync_ReturnsLatestVersionWhenAlreadyCurrent()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            Redirect("https://github.com/jaredfholgate/into-focus/releases/tag/v1.2.3")));

        var result = await new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3, 0));

        Assert.Equal(new Version(1, 2, 3), result.LatestVersion);
        Assert.Null(result.Available);
    }

    [Theory]
    [InlineData("https://example.test/jaredfholgate/into-focus/releases/tag/v1.2.3")]
    [InlineData("https://github.com/example/into-focus/releases/tag/v1.2.3")]
    [InlineData("https://github.com/jaredfholgate/into-focus/releases/tag/latest")]
    [InlineData("https://github.com/jaredfholgate/into-focus/releases/tag/v1.2")]
    [InlineData("https://github.com/jaredfholgate/into-focus/releases/tag/v1.2.3?draft=true")]
    public async Task CheckAsync_RejectsUntrustedOrMalformedRedirect(
        string location)
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            Redirect(location)));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 2)));
    }

    [Fact]
    public async Task CheckAsync_TrustedRedirectBuildsArchitecturePackageUrls()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            Redirect("https://github.com/jaredfholgate/into-focus/releases/tag/v1.2.3")));
        var client = new GitHubUpdateClient(http);

        var result = await client.CheckAsync(new Version(1, 2, 2));

        Assert.Equal(new Version(1, 2, 3), result.LatestVersion);
        Assert.NotNull(result.Available);
        Assert.EndsWith(
            UpdateArchitecture.ArchiveAsset(
                RuntimeInformation.OSArchitecture),
            result.Available.Archive!.AbsolutePath,
            StringComparison.Ordinal);
        Assert.EndsWith(
            UpdateArchitecture.ChecksumAsset(
                RuntimeInformation.OSArchitecture),
            result.Available.ArchiveChecksums!.AbsolutePath,
            StringComparison.Ordinal);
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
    public async Task CheckAsync_ReportsRateLimitInsteadOfUpToDate()
    {
        using var http = new HttpClient(new ResponseHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests)));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new GitHubUpdateClient(http).CheckAsync(new Version(1, 2, 3)));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.StatusCode);
        Assert.Contains("429", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsUnexpectedAssetHost()
    {
        var json = ReleaseJson("v1.2.3").Replace(
            "https://github.com/jaredfholgate/into-focus/releases/download/",
            "https://example.test/jaredfholgate/into-focus/releases/download/",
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

    [Fact]
    public async Task StageAsync_ExtractsVerifiedArchitectureArchive()
    {
        var executable = Encoding.UTF8.GetBytes("new executable");
        var notice = Encoding.UTF8.GetBytes("MIT notice");
        var readme = Encoding.UTF8.GetBytes("install instructions");
        var archive = Archive(
            (GitHubUpdateClient.ExecutableAsset, executable),
            (GitHubUpdateClient.NoticeAsset, notice),
            (GitHubUpdateClient.ReadmeAsset, readme));
        var archiveName = UpdateArchitecture.ArchiveAsset(Architecture.Arm64);
        var manifest = string.Join(
            "\n",
            $"{Hash(executable)}  {GitHubUpdateClient.ExecutableAsset}",
            $"{Hash(notice)}  {GitHubUpdateClient.NoticeAsset}",
            $"{Hash(readme)}  {GitHubUpdateClient.ReadmeAsset}",
            $"{Hash(archive)}  {archiveName}");
        var responses = new Dictionary<string, byte[]>
        {
            [Download(archiveName)] = archive,
            [Download(UpdateArchitecture.ChecksumAsset(Architecture.Arm64))] =
                Encoding.UTF8.GetBytes(manifest),
        };
        using var http = new HttpClient(new StaticHandler(responses));
        var update = GitHubUpdateClient.Parse(
            ReleaseJson("v1.2.3", includeArchives: true),
            new Version(1, 2, 2),
            Architecture.Arm64)!;
        var root = NewDirectory();
        try
        {
            var staged = await new GitHubUpdateClient(http).StageAsync(update, root);

            Assert.Equal(executable, await File.ReadAllBytesAsync(staged.ExecutablePath));
            Assert.Equal(notice, await File.ReadAllBytesAsync(staged.NoticePath));
            Assert.Equal(readme, await File.ReadAllBytesAsync(staged.ReadmePath!));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task StageAsync_RemovesArchiveStagingOnChecksumFailure()
    {
        var archiveName = UpdateArchitecture.ArchiveAsset(Architecture.X64);
        var archive = Archive(
            (GitHubUpdateClient.ExecutableAsset, Encoding.UTF8.GetBytes("exe")),
            (GitHubUpdateClient.NoticeAsset, Encoding.UTF8.GetBytes("notice")),
            (GitHubUpdateClient.ReadmeAsset, Encoding.UTF8.GetBytes("readme")));
        var responses = new Dictionary<string, byte[]>
        {
            [Download(archiveName)] = archive,
            [Download(UpdateArchitecture.ChecksumAsset(Architecture.X64))] =
                Encoding.UTF8.GetBytes(
                    new string('0', 64) + $"  {archiveName}\n" +
                    $"{Hash(Encoding.UTF8.GetBytes("exe"))}  {GitHubUpdateClient.ExecutableAsset}\n" +
                    $"{Hash(Encoding.UTF8.GetBytes("notice"))}  {GitHubUpdateClient.NoticeAsset}\n" +
                    $"{Hash(Encoding.UTF8.GetBytes("readme"))}  {GitHubUpdateClient.ReadmeAsset}"),
        };
        using var http = new HttpClient(new StaticHandler(responses));
        var update = GitHubUpdateClient.Parse(
            ReleaseJson("v1.2.3", includeArchives: true),
            new Version(1, 2, 2),
            Architecture.X64)!;
        var root = NewDirectory();
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                new GitHubUpdateClient(http).StageAsync(update, root));
            Assert.Empty(Directory.EnumerateDirectories(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/absolute.txt")]
    public async Task StageAsync_RejectsUnsafeArchivePath(string path)
    {
        var archive = Archive(
            (GitHubUpdateClient.ExecutableAsset, Encoding.UTF8.GetBytes("exe")),
            (GitHubUpdateClient.NoticeAsset, Encoding.UTF8.GetBytes("notice")),
            (path, Encoding.UTF8.GetBytes("readme")));

        await AssertUnsafeArchiveRejected(archive);
    }

    [Fact]
    public async Task StageAsync_RejectsDuplicateArchiveEntry()
    {
        var archive = Archive(
            (GitHubUpdateClient.ExecutableAsset, Encoding.UTF8.GetBytes("exe")),
            (GitHubUpdateClient.ReadmeAsset, Encoding.UTF8.GetBytes("readme")),
            (GitHubUpdateClient.ReadmeAsset, Encoding.UTF8.GetBytes("readme")));

        await AssertUnsafeArchiveRejected(archive);
    }

    [Fact]
    public async Task StageAsync_RejectsArchiveSymlink()
    {
        var archive = Archive(
            unchecked((int)(0xA1FFL << 16)),
            (GitHubUpdateClient.ExecutableAsset, Encoding.UTF8.GetBytes("exe")),
            (GitHubUpdateClient.NoticeAsset, Encoding.UTF8.GetBytes("notice")),
            (GitHubUpdateClient.ReadmeAsset, Encoding.UTF8.GetBytes("readme")));

        await AssertUnsafeArchiveRejected(archive);
    }

    [Fact]
    public async Task StageAsync_RejectsOversizedArchiveEntry()
    {
        var archive = Archive(
            (GitHubUpdateClient.ExecutableAsset, Encoding.UTF8.GetBytes("exe")),
            (GitHubUpdateClient.NoticeAsset, Encoding.UTF8.GetBytes("notice")),
            (GitHubUpdateClient.ReadmeAsset, new byte[1024 * 1024 + 1]));

        await AssertUnsafeArchiveRejected(archive);
    }

    [Fact]
    public void ParseChecksums_RejectsDuplicateEntries()
    {
        var line = $"{new string('A', 64)}  {GitHubUpdateClient.ExecutableAsset}";

        var error = Assert.Throws<InvalidDataException>(
            () => GitHubUpdateClient.ParseChecksums(
                $"{line}\n{line}\n" +
                $"{new string('B', 64)}  {GitHubUpdateClient.NoticeAsset}"));

        Assert.Contains("repeats", error.Message, StringComparison.Ordinal);
    }

    private static string ReleaseJson(string tag, bool includeArchives = false)
    {
        var url = $"https://github.com/jaredfholgate/into-focus/releases/download/{tag}";
        var archiveAssets = includeArchives
            ? $$"""
                ,
                { "name": "{{UpdateArchitecture.ArchiveAsset(Architecture.X64)}}", "browser_download_url": "{{url}}/{{UpdateArchitecture.ArchiveAsset(Architecture.X64)}}" },
                { "name": "{{UpdateArchitecture.ArchiveAsset(Architecture.Arm64)}}", "browser_download_url": "{{url}}/{{UpdateArchitecture.ArchiveAsset(Architecture.Arm64)}}" },
                { "name": "{{UpdateArchitecture.ChecksumAsset(Architecture.Arm64)}}", "browser_download_url": "{{url}}/{{UpdateArchitecture.ChecksumAsset(Architecture.Arm64)}}" }
                """
            : string.Empty;
        return $$"""
            {
              "tag_name": "{{tag}}",
              "html_url": "https://github.com/jaredfholgate/into-focus/releases/tag/{{tag}}",
              "assets": [
                { "name": "{{GitHubUpdateClient.ExecutableAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.ExecutableAsset}}" },
                { "name": "{{GitHubUpdateClient.NoticeAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.NoticeAsset}}" },
                { "name": "{{GitHubUpdateClient.ChecksumAsset}}", "browser_download_url": "{{url}}/{{GitHubUpdateClient.ChecksumAsset}}" }
                {{archiveAssets}}
              ]
            }
            """;
    }

    private static string Download(string asset) =>
        $"https://github.com/jaredfholgate/into-focus/releases/download/v1.2.3/{asset}";

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(location);
        return response;
    }

    private static byte[] Archive(
        params (string Name, byte[] Content)[] entries) =>
        Archive(0, entries);

    private static byte[] Archive(
        int finalEntryAttributes,
        params (string Name, byte[] Content)[] entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < entries.Length; index++)
            {
                var entry = archive.CreateEntry(entries[index].Name);
                if (index == entries.Length - 1)
                    entry.ExternalAttributes = finalEntryAttributes;
                using var content = entry.Open();
                content.Write(entries[index].Content);
            }
        }
        return output.ToArray();
    }

    private static async Task AssertUnsafeArchiveRejected(byte[] archive)
    {
        var archiveName = UpdateArchitecture.ArchiveAsset(Architecture.X64);
        var manifest = string.Join(
            "\n",
            $"{Hash(archive)}  {archiveName}",
            $"{Hash(Encoding.UTF8.GetBytes("exe"))}  {GitHubUpdateClient.ExecutableAsset}",
            $"{Hash(Encoding.UTF8.GetBytes("notice"))}  {GitHubUpdateClient.NoticeAsset}",
            $"{Hash(Encoding.UTF8.GetBytes("readme"))}  {GitHubUpdateClient.ReadmeAsset}");
        var responses = new Dictionary<string, byte[]>
        {
            [Download(archiveName)] = archive,
            [Download(UpdateArchitecture.ChecksumAsset(Architecture.X64))] =
                Encoding.UTF8.GetBytes(manifest),
        };
        using var http = new HttpClient(new StaticHandler(responses));
        var update = GitHubUpdateClient.Parse(
            ReleaseJson("v1.2.3", includeArchives: true),
            new Version(1, 2, 2),
            Architecture.X64)!;
        var root = NewDirectory();
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                new GitHubUpdateClient(http).StageAsync(update, root));
            Assert.Empty(Directory.EnumerateDirectories(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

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
