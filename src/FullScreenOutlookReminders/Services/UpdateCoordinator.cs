using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class UpdateCoordinator : IDisposable
{
    private readonly HttpClient http = new()
    {
        Timeout = TimeSpan.FromSeconds(60),
    };
    private readonly GitHubUpdateClient client;
    private readonly SemaphoreSlim checkGate = new(1, 1);
    private readonly string dataPath;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private bool disposed;

    public UpdateCoordinator(string dataPath)
    {
        this.dataPath = dataPath;
        client = new GitHubUpdateClient(http);
    }

    public AvailableUpdate? Available { get; private set; }
    public string Status { get; private set; } = "Updates are checked only when requested.";
    public event Action<string>? StatusChanged;
    public event Action<AvailableUpdate?>? AvailableChanged;

    public async Task CheckAsync(Version? currentVersion = null)
    {
        if (disposed || !await checkGate.WaitAsync(0)) return;
        try
        {
            PublishStatus("Checking for updates...");
            currentVersion ??= typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0);
            Available = await client.CheckAsync(currentVersion);
            PublishStatus(
                Available is null
                    ? "You're on the latest version."
                    : $"Version {Available.Version} is available. Install only after review.");
            _ = dispatcher.InvokeAsync(() => AvailableChanged?.Invoke(Available));
        }
        catch (Exception ex)
        {
            PublishStatus($"Update check failed: {ex.Message}");
        }
        finally
        {
            checkGate.Release();
        }
    }

    public async Task<bool> InstallAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (Available is null) return false;
        var processPath = Environment.ProcessPath;
        var localApplicationData =
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(processPath) ||
            !UpdateInstallPolicy.IsExpectedInstallPath(processPath, localApplicationData))
        {
            PublishStatus("Updates can only be installed from the per-user installed copy.");
            return false;
        }
        var installDirectory = Path.GetDirectoryName(processPath)!;
        if (!CanWriteTo(installDirectory))
        {
            PublishStatus("The application folder is not writable, so this copy cannot self-update.");
            return false;
        }

        try
        {
            PublishStatus("Downloading and verifying update...");
            var staged = await client.StageAsync(
                Available,
                Path.Combine(dataPath, "updates"),
                cancellationToken);
            var noticeTarget = Path.Combine(installDirectory, GitHubUpdateClient.NoticeAsset);
            WindowsUpdateInstaller.LaunchStaged(
                staged,
                processPath,
                noticeTarget);
            PublishStatus("Installing update and restarting...");
            return true;
        }
        catch (Exception ex)
        {
            PublishStatus($"Update could not be installed: {ex.Message}");
            return false;
        }
    }

    public string? ReadPreviousFailure()
    {
        var path = Path.Combine(dataPath, "update-error.txt");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public void ClearPreviousFailure()
    {
        var path = Path.Combine(dataPath, "update-error.txt");
        if (File.Exists(path)) File.Delete(path);
    }

    public void TryCleanStaging()
    {
        var root = Path.Combine(dataPath, "updates");
        if (!Directory.Exists(root)) return;
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private void PublishStatus(string status)
    {
        Status = status;
        _ = dispatcher.InvokeAsync(() => StatusChanged?.Invoke(status));
    }

    private static bool CanWriteTo(string directory)
    {
        try
        {
            var checkPath = Path.Combine(directory, $".update-check-{Guid.NewGuid():N}.tmp");
            using (File.Create(checkPath, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        checkGate.Dispose();
        http.Dispose();
    }
}
