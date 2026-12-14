using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FullScreenOutlookReminders.Core;

public sealed record AvailableUpdate(
    Version Version,
    string TagName,
    Uri ReleasePage,
    Uri Executable,
    Uri Notice,
    Uri Checksums);

public sealed record UpdateCheckResult(
    Version? LatestVersion,
    AvailableUpdate? Available);

public sealed record StagedUpdate(
    Version Version,
    string ExecutablePath,
    string NoticePath,
    string DirectoryPath,
    string ExecutableHash,
    string NoticeHash);

public sealed partial class GitHubUpdateClient
{
    public const string ExecutableAsset = "FullScreenOutlookReminders.exe";
    public const string NoticeAsset = "THIRD-PARTY-NOTICES.txt";
    public const string ChecksumAsset = "FullScreenOutlookReminders-win-x64.sha256";

    private const string RepositoryPath = "/jaredfholgate/full-screen-outlook-reminders";
    private static readonly Uri Repository =
        new("https://api.github.com/repos/jaredfholgate/full-screen-outlook-reminders");
    private static readonly Uri LatestRelease =
        new("https://api.github.com/repos/jaredfholgate/full-screen-outlook-reminders/releases/latest");
    private readonly HttpClient http;

    public GitHubUpdateClient(HttpClient http) => this.http = http;

    public async Task<UpdateCheckResult> CheckAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        using var request = NewRequest(LatestRelease);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            await VerifyRepositoryAsync(cancellationToken);
            return new UpdateCheckResult(null, null);
        }
        EnsureSuccess(response, "GitHub's latest-release check");
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var latestVersion = ParseVersionFromJson(json);
        return new UpdateCheckResult(
            latestVersion,
            Normalize(latestVersion) > Normalize(currentVersion)
                ? Parse(json, currentVersion)
                : null);
    }

    public async Task<StagedUpdate> StageAsync(
        AvailableUpdate update,
        string stagingRoot,
        CancellationToken cancellationToken = default)
    {
        var directory = Path.Combine(
            stagingRoot,
            $"{update.Version}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var manifest = Encoding.UTF8.GetString(
                await DownloadAsync(update.Checksums, maxBytes: 64 * 1024, cancellationToken));
            var hashes = ParseChecksums(manifest);
            var executablePath = Path.Combine(directory, ExecutableAsset);
            var noticePath = Path.Combine(directory, NoticeAsset);
            await DownloadVerifiedAsync(
                update.Executable,
                executablePath,
                hashes[ExecutableAsset],
                200 * 1024 * 1024,
                cancellationToken);
            await DownloadVerifiedAsync(
                update.Notice,
                noticePath,
                hashes[NoticeAsset],
                1024 * 1024,
                cancellationToken);
            return new StagedUpdate(
                update.Version,
                executablePath,
                noticePath,
                directory,
                hashes[ExecutableAsset],
                hashes[NoticeAsset]);
        }
        catch
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            throw;
        }
    }

    public static AvailableUpdate? Parse(string json, Version currentVersion)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString()
            ?? throw new InvalidDataException("The release has no tag.");
        var availableVersion = ParseVersion(tag);
        if (Normalize(availableVersion) <= Normalize(currentVersion)) return null;

        var releasePage = RequiredHttpsUri(
            root.GetProperty("html_url").GetString(),
            $"https://github.com{RepositoryPath}/releases/tag/{tag}");
        var assets = root.GetProperty("assets")
            .EnumerateArray()
            .Select(asset => (
                Name: asset.GetProperty("name").GetString(),
                Url: asset.GetProperty("browser_download_url").GetString()))
            .Where(asset => asset.Name is not null && asset.Url is not null)
            .ToDictionary(
                asset => asset.Name!,
                asset => RequiredAssetUri(asset.Url, tag, asset.Name!),
                StringComparer.Ordinal);
        return new AvailableUpdate(
            availableVersion,
            tag,
            releasePage,
            RequireAsset(assets, ExecutableAsset),
            RequireAsset(assets, NoticeAsset),
            RequireAsset(assets, ChecksumAsset));
    }

    public static IReadOnlyDictionary<string, string> ParseChecksums(string manifest)
    {
        var checksums = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in manifest.Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = ChecksumLine().Match(line);
            if (!match.Success)
                throw new InvalidDataException("The release checksum file is invalid.");
            var fileName = match.Groups["name"].Value;
            if (fileName is ExecutableAsset or NoticeAsset)
                checksums[fileName] = match.Groups["hash"].Value.ToUpperInvariant();
        }
        if (!checksums.ContainsKey(ExecutableAsset) || !checksums.ContainsKey(NoticeAsset))
            throw new InvalidDataException("The release checksum file is missing required assets.");
        return checksums;
    }

    internal static Version ParseVersionFromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var tag = document.RootElement.GetProperty("tag_name").GetString()
            ?? throw new InvalidDataException("The release has no tag.");
        return ParseVersion(tag);
    }

    private async Task DownloadVerifiedAsync(
        Uri source,
        string destination,
        string expectedHash,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        var content = await DownloadAsync(source, maxBytes, cancellationToken);
        var actualHash = Convert.ToHexString(SHA256.HashData(content));
        if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The downloaded {Path.GetFileName(destination)} failed its checksum.");
        var temporary = destination + ".part";
        await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        File.Move(temporary, destination, overwrite: true);
    }

    private async Task<byte[]> DownloadAsync(
        Uri source,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, source);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("FullScreenOutlookReminders", "1"));
        using var response = await http.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length > maxBytes)
            throw new InvalidDataException("The update asset is too large.");
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && !IsAllowedDownloadUri(finalUri))
            throw new InvalidDataException("The update redirected to an unsupported download host.");
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await input.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            if (output.Length + read > maxBytes)
                throw new InvalidDataException("The update asset is too large.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return output.ToArray();
    }

    private static Uri RequireAsset(
        IReadOnlyDictionary<string, Uri> assets,
        string assetName) =>
        assets.TryGetValue(assetName, out var uri)
            ? uri
            : throw new InvalidDataException($"The release is missing {assetName}.");

    private async Task VerifyRepositoryAsync(CancellationToken cancellationToken)
    {
        using var request = NewRequest(Repository);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new HttpRequestException(
                "The GitHub update repository is missing or inaccessible.");
        }
        EnsureSuccess(response, "GitHub repository lookup");
    }

    private static HttpRequestMessage NewRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("FullScreenOutlookReminders", "1"));
        return request;
    }

    private static Version ParseVersion(string tag)
    {
        var versionText = tag.StartsWith('v') || tag.StartsWith('V') ? tag[1..] : tag;
        return Version.TryParse(versionText, out var version)
            ? version
            : throw new InvalidDataException($"Release tag '{tag}' is not a supported version.");
    }

    private static Version Normalize(Version version) =>
        new(
            version.Major,
            Math.Max(0, version.Minor),
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));

    private static void EnsureSuccess(HttpResponseMessage response, string operation)
    {
        if (response.IsSuccessStatusCode) return;
        var reason = string.IsNullOrWhiteSpace(response.ReasonPhrase)
            ? string.Empty
            : $" {response.ReasonPhrase}";
        throw new HttpRequestException(
            $"{operation} failed ({(int)response.StatusCode}{reason}).",
            null,
            response.StatusCode);
    }

    private static Uri RequiredHttpsUri(string? value, string expected)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Path), expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The release page URL is not trusted.");
        }
        return uri;
    }

    private static Uri RequiredAssetUri(string? value, string tag, string assetName)
    {
        var expected = $"https://github.com{RepositoryPath}/releases/download/{tag}/{assetName}";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.AbsoluteUri, expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The release contains an invalid {assetName} URL.");
        }
        return uri;
    }

    private static bool IsAllowedDownloadUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host is
            "github.com" or
            "objects.githubusercontent.com" or
            "release-assets.githubusercontent.com";

    [GeneratedRegex(
        @"^(?<hash>[0-9a-fA-F]{64})\s+\*?(?<name>[^\s]+)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ChecksumLine();
}
