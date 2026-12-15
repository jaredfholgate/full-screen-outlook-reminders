using System.Net;
using System.Net.Http.Headers;
using System.IO.Compression;
using System.Runtime.InteropServices;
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
    Uri Checksums,
    Uri? Archive = null,
    Uri? ArchiveChecksums = null);

public sealed record UpdateCheckResult(
    Version? LatestVersion,
    AvailableUpdate? Available);

public sealed record StagedUpdate(
    Version Version,
    string ExecutablePath,
    string NoticePath,
    string DirectoryPath,
    string ExecutableHash,
    string NoticeHash,
    string? ReadmePath = null,
    string? ReadmeHash = null);

public sealed partial class GitHubUpdateClient
{
    public const string ExecutableAsset = "IntoFocus.exe";
    public const string NoticeAsset = "THIRD-PARTY-NOTICES.txt";
    public const string ReadmeAsset = "README.md";
    public const string ChecksumAsset = "IntoFocus-win-x64.sha256";

    private const long MaxArchiveBytes = 200L * 1024 * 1024;
    private const long MaxPackageBytes = 250L * 1024 * 1024;
    private const long MaxExecutableBytes = 200L * 1024 * 1024;
    private const long MaxDocumentationBytes = 1024 * 1024;
    private const string RepositoryPath = "/jaredfholgate/into-focus";
    private static readonly Uri Repository =
        new("https://github.com/jaredfholgate/into-focus");
    private static readonly Uri LatestRelease =
        new("https://github.com/jaredfholgate/into-focus/releases/latest");
    private readonly HttpClient http;
    private readonly HttpClient discoveryHttp;

    public GitHubUpdateClient(
        HttpClient http,
        HttpClient? discoveryHttp = null)
    {
        this.http = http;
        this.discoveryHttp = discoveryHttp ?? http;
    }

    public async Task<UpdateCheckResult> CheckAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        using var request = NewWebRequest(LatestRelease);
        using var response = await discoveryHttp.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            await VerifyRepositoryAsync(cancellationToken);
            return new UpdateCheckResult(null, null);
        }
        var redirect = RedirectTarget(response, request.RequestUri!);
        var tag = ParseLatestReleaseTag(redirect);
        var availableVersion = ParseVersion(tag);
        return new UpdateCheckResult(
            availableVersion,
            ForReleaseTag(tag, currentVersion));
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
            if (update.Archive is not null)
                return await StageArchiveAsync(update, directory, cancellationToken);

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

    public static AvailableUpdate? Parse(
        string json,
        Version currentVersion,
        Architecture? osArchitecture = null)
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
        var archiveName = UpdateArchitecture.ArchiveAsset(osArchitecture);
        var archiveChecksumsName = UpdateArchitecture.ChecksumAsset(osArchitecture);
        var architecture = osArchitecture ?? RuntimeInformation.OSArchitecture;
        var archive = assets.TryGetValue(archiveName, out var archiveUri)
            ? archiveUri
            : architecture == Architecture.Arm64
                ? throw new InvalidDataException($"The release is missing {archiveName}.")
                : null;
        var archiveChecksums = assets.TryGetValue(
            archiveChecksumsName,
            out var archiveChecksumsUri)
            ? archiveChecksumsUri
            : architecture == Architecture.Arm64
                ? throw new InvalidDataException(
                    $"The release is missing {archiveChecksumsName}.")
                : null;
        return new AvailableUpdate(
            availableVersion,
            tag,
            releasePage,
            RequireAsset(assets, ExecutableAsset),
            RequireAsset(assets, NoticeAsset),
            RequireAsset(assets, ChecksumAsset),
            archive,
            archiveChecksums);
    }

    public static AvailableUpdate? ForReleaseTag(
        string tag,
        Version currentVersion,
        Architecture? osArchitecture = null)
    {
        ValidateReleaseTag(tag);
        var availableVersion = ParseVersion(tag);
        if (Normalize(availableVersion) <= Normalize(currentVersion)) return null;
        var releaseRoot =
            $"https://github.com{RepositoryPath}/releases";
        var archiveName = UpdateArchitecture.ArchiveAsset(osArchitecture);
        var archiveChecksumsName =
            UpdateArchitecture.ChecksumAsset(osArchitecture);
        return new AvailableUpdate(
            availableVersion,
            tag,
            new Uri($"{releaseRoot}/tag/{tag}"),
            ReleaseDownload(tag, ExecutableAsset),
            ReleaseDownload(tag, NoticeAsset),
            ReleaseDownload(tag, ChecksumAsset),
            ReleaseDownload(tag, archiveName),
            ReleaseDownload(tag, archiveChecksumsName));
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
            if (!checksums.TryAdd(
                    fileName,
                    match.Groups["hash"].Value.ToUpperInvariant()))
            {
                throw new InvalidDataException(
                    $"The release checksum file repeats {fileName}.");
            }
        }
        if (!checksums.ContainsKey(ExecutableAsset) || !checksums.ContainsKey(NoticeAsset))
            throw new InvalidDataException("The release checksum file is missing required assets.");
        return checksums;
    }

    private async Task<StagedUpdate> StageArchiveAsync(
        AvailableUpdate update,
        string directory,
        CancellationToken cancellationToken)
    {
        if (update.ArchiveChecksums is null)
            throw new InvalidDataException("The update archive has no checksum manifest.");
        var manifest = Encoding.UTF8.GetString(
            await DownloadAsync(
                update.ArchiveChecksums,
                maxBytes: 64 * 1024,
                cancellationToken));
        var hashes = ParseChecksums(manifest);
        var archiveName = Path.GetFileName(update.Archive!.LocalPath);
        var archiveHash = RequireChecksum(hashes, archiveName);
        var archiveBytes = await DownloadAsync(
            update.Archive,
            MaxArchiveBytes,
            cancellationToken);
        if (!Convert.ToHexString(SHA256.HashData(archiveBytes)).Equals(
                archiveHash,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"The downloaded {archiveName} failed its checksum.");
        }

        var limits = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            [ExecutableAsset] = MaxExecutableBytes,
            [NoticeAsset] = MaxDocumentationBytes,
            [ReadmeAsset] = MaxDocumentationBytes,
        };
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        long totalBytes = 0;
        using (var archive = new ZipArchive(new MemoryStream(archiveBytes), ZipArchiveMode.Read))
        {
            if (archive.Entries.Count != limits.Count)
                throw new InvalidDataException(
                    "The update archive does not contain the expected files.");
            foreach (var entry in archive.Entries)
            {
                if (!limits.TryGetValue(entry.FullName, out var limit) ||
                    Path.IsPathRooted(entry.FullName) ||
                    entry.FullName.Contains('/', StringComparison.Ordinal) ||
                    entry.FullName.Contains('\\', StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        "The update archive contains an unexpected path.");
                }
                if (!paths.TryAdd(
                        entry.FullName,
                        Path.Combine(directory, entry.FullName)))
                {
                    throw new InvalidDataException(
                        $"The update archive repeats {entry.FullName}.");
                }
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException(
                        "The update archive contains a symbolic link.");
                if (entry.Length > limit || entry.Length < 0)
                    throw new InvalidDataException(
                        $"The update archive entry {entry.FullName} is too large.");
                totalBytes += entry.Length;
                if (totalBytes > MaxPackageBytes)
                    throw new InvalidDataException(
                        "The update archive expands beyond the size limit.");
                await using var input = entry.Open();
                await CopyLimitedAsync(
                    input,
                    paths[entry.FullName],
                    limit,
                    cancellationToken);
            }
        }
        foreach (var expected in limits.Keys)
        {
            if (!paths.TryGetValue(expected, out var path))
                throw new InvalidDataException(
                    $"The update archive is missing {expected}.");
            if (!IsHash(path, RequireChecksum(hashes, expected)))
                throw new InvalidDataException(
                    $"The extracted {expected} failed its checksum.");
        }
        return new StagedUpdate(
            update.Version,
            paths[ExecutableAsset],
            paths[NoticeAsset],
            directory,
            RequireChecksum(hashes, ExecutableAsset),
            RequireChecksum(hashes, NoticeAsset),
            paths[ReadmeAsset],
            RequireChecksum(hashes, ReadmeAsset));
    }

    private static string RequireChecksum(
        IReadOnlyDictionary<string, string> hashes,
        string fileName) =>
        hashes.TryGetValue(fileName, out var hash)
            ? hash
            : throw new InvalidDataException(
                $"The release checksum file is missing {fileName}.");

    private static async Task CopyLimitedAsync(
        Stream input,
        string destination,
        long limit,
        CancellationToken cancellationToken)
    {
        var temporary = destination + ".part";
        await using (var output = File.Create(temporary))
        {
            var buffer = new byte[81920];
            long copied = 0;
            while (true)
            {
                var read = await input.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                copied += read;
                if (copied > limit)
                    throw new InvalidDataException(
                        $"The update archive entry {Path.GetFileName(destination)} is too large.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        File.Move(temporary, destination, overwrite: true);
    }

    private static bool IsHash(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(
            expected,
            StringComparison.OrdinalIgnoreCase);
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
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, source);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("IntoFocus", "1"));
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
        using var request = NewWebRequest(Repository);
        using var response = await discoveryHttp.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new HttpRequestException(
                "The GitHub update repository is missing or inaccessible.",
                null,
                response.StatusCode);
        }
        EnsureSuccess(response, "GitHub repository page check");
    }

    private static Uri RedirectTarget(
        HttpResponseMessage response,
        Uri requested)
    {
        var status = (int)response.StatusCode;
        if (status is >= 300 and <= 399)
        {
            if (response.Headers.Location is not { } location)
                throw new InvalidDataException(
                    "GitHub's latest-release redirect is missing a location.");
            return new Uri(requested, location);
        }
        if (response.IsSuccessStatusCode)
        {
            return response.RequestMessage?.RequestUri ??
                throw new InvalidDataException(
                    "GitHub's latest-release response has no final URL.");
        }
        EnsureSuccess(response, "GitHub's latest-release check");
        throw new InvalidDataException(
            "GitHub's latest-release response was not usable.");
    }

    private static HttpRequestMessage NewWebRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("IntoFocus", "1"));
        return request;
    }

    private static string ParseLatestReleaseTag(Uri location)
    {
        if (location.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(
                location.Host,
                "github.com",
                StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(location.UserInfo) ||
            !location.IsDefaultPort ||
            !string.IsNullOrEmpty(location.Query) ||
            !string.IsNullOrEmpty(location.Fragment))
        {
            throw new InvalidDataException(
                "GitHub's latest-release redirect is not trusted.");
        }
        var prefix = $"{RepositoryPath}/releases/tag/";
        if (!location.AbsolutePath.StartsWith(
                prefix,
                StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "GitHub's latest-release redirect has an unexpected path.");
        }
        var tag = Uri.UnescapeDataString(location.AbsolutePath[prefix.Length..]);
        ValidateReleaseTag(tag);
        return tag;
    }

    private static void ValidateReleaseTag(string tag)
    {
        if (!Regex.IsMatch(
                tag,
                @"^v[0-9]+\.[0-9]+\.[0-9]+$",
                RegexOptions.CultureInvariant))
        {
            throw new InvalidDataException(
                $"Release tag '{tag}' is not a supported version.");
        }
        ParseVersion(tag);
    }

    private static Uri ReleaseDownload(string tag, string assetName) =>
        new(
            $"https://github.com{RepositoryPath}/releases/download/{tag}/{assetName}");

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
