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
    private readonly HttpClient discoveryHttp =
        new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(60),
        };
    private readonly GitHubUpdateClient client;
    private readonly SemaphoreSlim checkGate = new(1, 1);
    private readonly SemaphoreSlim installGate = new(1, 1);
    private readonly string dataPath;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private bool disposed;

    public UpdateCoordinator(string dataPath)
    {
        this.dataPath = dataPath;
        client = new GitHubUpdateClient(http, discoveryHttp);
        CurrentVersion = typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0);
    }

    public Version CurrentVersion { get; }
    public Version? LatestVersion { get; private set; }
    public AvailableUpdate? Available { get; private set; }
    public bool HasChecked { get; private set; }
    public bool IsChecking { get; private set; }
    public bool IsInstalling { get; private set; }
    public bool IsBusy => IsChecking || IsInstalling;
    public string Status { get; private set; } = "Updates are checked only when requested.";
    public event Action<string>? StatusChanged;
    public event Action<AvailableUpdate?>? AvailableChanged;
    public event Action? StateChanged;

    internal void SetPreviewState(AvailableUpdate available)
    {
        LatestVersion = available.Version;
        Available = available;
        HasChecked = true;
        Status = $"Version {DisplayVersion(available.Version)} is available.";
    }

    public async Task CheckAsync()
    {
        if (disposed || !await checkGate.WaitAsync(0)) return;
        try
        {
            IsChecking = true;
            HasChecked = false;
            LatestVersion = null;
            Available = null;
            ClearPreviousFailure();
            PublishAvailable();
            PublishStatus("Checking GitHub for the latest stable release...");
            var result = await client.CheckAsync(CurrentVersion);
            LatestVersion = result.LatestVersion;
            Available = result.Available;
            HasChecked = true;
            PublishStatus(
                LatestVersion is null
                    ? "No published stable release is available yet."
                    : Available is null
                        ? $"No upgrade needed; latest stable version is {DisplayVersion(LatestVersion)}."
                        : $"Version {DisplayVersion(Available.Version)} is available.");
            PublishAvailable();
        }
        catch (Exception ex)
        {
            Available = null;
            LatestVersion = null;
            PublishAvailable();
            PublishStatus($"Update check failed: {ex.Message}");
        }
        finally
        {
            IsChecking = false;
            PublishState();
            checkGate.Release();
        }
    }

    public async Task<bool> InstallAvailableAsync(CancellationToken cancellationToken = default)
    {
        if (Available is not { } available ||
            disposed ||
            !await installGate.WaitAsync(0, cancellationToken))
            return false;
        IsInstalling = true;
        PublishState();
        try
        {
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

            PublishStatus("Downloading and verifying update...");
            var staged = await client.StageAsync(
                available,
                Path.Combine(dataPath, "updates"),
                cancellationToken);
            var noticeTarget = Path.Combine(installDirectory, GitHubUpdateClient.NoticeAsset);
            var readmeTarget = Path.Combine(installDirectory, GitHubUpdateClient.ReadmeAsset);
            PublishStatus("Starting the verified update installer...");
            WindowsUpdateInstaller.LaunchStaged(
                staged,
                processPath,
                noticeTarget,
                readmeTarget);
            PublishStatus("Installing update and restarting...");
            return true;
        }
        catch (Exception ex)
        {
            PublishStatus($"Update could not be installed: {ex.Message}");
            return false;
        }
        finally
        {
            IsInstalling = false;
            PublishState();
            installGate.Release();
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

    public void ReportDeferred(string status) => PublishStatus(status);

    public void TryCleanStaging()
    {
        if (Environment.ProcessPath is { } processPath &&
            Path.GetDirectoryName(processPath) is { } installDirectory)
        {
            UpdateLaunchFile.TryCleanPrevious(installDirectory);
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                if (Directory.Exists(installDirectory))
                    UpdateLaunchFile.TryCleanPrevious(installDirectory);
            });
        }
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
        _ = dispatcher.InvokeAsync(() =>
        {
            StatusChanged?.Invoke(status);
            StateChanged?.Invoke();
        });
    }

    private void PublishAvailable() =>
        _ = dispatcher.InvokeAsync(() =>
        {
            AvailableChanged?.Invoke(Available);
            StateChanged?.Invoke();
        });

    private void PublishState() =>
        _ = dispatcher.InvokeAsync(() => StateChanged?.Invoke());

    public static string DisplayVersion(Version version) =>
        version.Revision > 0
            ? version.ToString()
            : version.ToString(Math.Max(2, version.Build >= 0 ? 3 : 2));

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
        installGate.Dispose();
        discoveryHttp.Dispose();
        http.Dispose();
    }
}
