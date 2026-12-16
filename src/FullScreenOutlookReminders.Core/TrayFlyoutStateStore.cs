using System.Text.Json;

namespace FullScreenOutlookReminders.Core;

public sealed class TrayFlyoutStateStore(string path)
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<TrayFlyoutBounds?> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path)) return null;
        await using var stream = File.OpenRead(path);
        var bounds = await JsonSerializer.DeserializeAsync<TrayFlyoutBounds>(
            stream,
            cancellationToken: cancellationToken);
        return bounds is { Width: > 0, Height: > 0 } ? bounds : null;
    }

    public async Task SaveAsync(
        TrayFlyoutBounds bounds,
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporaryPath = path + ".tmp";
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    bounds,
                    cancellationToken: cancellationToken);
            }
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            gate.Release();
        }
    }
}
