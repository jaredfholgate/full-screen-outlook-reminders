using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FullScreenOutlookReminders.Core;

public sealed class ReminderMarkerStore(string path)
{
    private sealed record Marker(string Hash, DateTimeOffset Expires);

    private readonly Dictionary<string, DateTimeOffset> markers = [];

    public async Task LoadAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path)) return;
        await using var stream = File.OpenRead(path);
        var saved = await JsonSerializer.DeserializeAsync<List<Marker>>(stream, cancellationToken: cancellationToken) ?? [];
        markers.Clear();
        foreach (var marker in saved.Where(item => item.Expires > now))
            markers[marker.Hash] = marker.Expires;
    }

    public IReadOnlySet<string> Current(DateTimeOffset now)
    {
        foreach (var expired in markers.Where(item => item.Value <= now).Select(item => item.Key).ToArray())
            markers.Remove(expired);
        return markers.Keys.ToHashSet(StringComparer.Ordinal);
    }

    public async Task MarkAsync(
        string eventKey,
        DateTimeOffset expires,
        CancellationToken cancellationToken = default)
    {
        markers[Hash(eventKey)] = expires;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporaryPath = path + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(
                stream,
                markers.Select(item => new Marker(item.Key, item.Value)).ToArray(),
                cancellationToken: cancellationToken);
        }
        File.Move(temporaryPath, path, overwrite: true);
    }

    public static string Hash(string eventKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(eventKey)));
}
