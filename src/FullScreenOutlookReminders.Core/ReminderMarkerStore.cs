using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FullScreenOutlookReminders.Core;

public sealed class ReminderMarkerStore(string path)
{
    private sealed record Marker(string Hash, DateTimeOffset Starts, DateTimeOffset Expires);

    private readonly Dictionary<string, Marker> markers = [];

    public async Task LoadAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path)) return;
        await using var stream = File.OpenRead(path);
        var saved = await JsonSerializer.DeserializeAsync<List<Marker>>(stream, cancellationToken: cancellationToken) ?? [];
        markers.Clear();
        foreach (var marker in saved.Where(item => item.Expires > now))
        {
            var migrated = marker.Starts == default ? marker with { Starts = marker.Expires } : marker;
            markers[marker.Hash] = migrated;
        }
    }

    public IReadOnlySet<string> Current(DateTimeOffset now)
    {
        foreach (var expired in markers.Where(item => item.Value.Expires <= now).Select(item => item.Key).ToArray())
            markers.Remove(expired);
        return markers.Keys.ToHashSet(StringComparer.Ordinal);
    }

    public async Task MarkAsync(
        string eventKey,
        DateTimeOffset starts,
        DateTimeOffset expires,
        CancellationToken cancellationToken = default)
    {
        markers[Hash(eventKey)] = new Marker(Hash(eventKey), starts, expires);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(
                stream,
                markers.Values.ToArray(),
                cancellationToken: cancellationToken);
        }
        File.Move(temporaryPath, path, overwrite: true);
    }

    public async Task ClearUpcomingAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        foreach (var upcoming in markers
                     .Where(item => item.Value.Starts > now)
                     .Select(item => item.Key)
                     .ToArray())
        {
            markers.Remove(upcoming);
        }
        if (!File.Exists(path) && markers.Count == 0) return;
        await SaveAsync(cancellationToken);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(
                stream,
                markers.Values.ToArray(),
                cancellationToken: cancellationToken);
        }
        File.Move(temporaryPath, path, overwrite: true);
    }

    public static string Hash(string eventKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(eventKey)));
}
