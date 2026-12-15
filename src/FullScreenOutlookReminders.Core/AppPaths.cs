namespace FullScreenOutlookReminders.Core;

public sealed class AppDataPathException(
    string? message,
    Exception? innerException = null)
    : Exception(message, innerException);

public static class AppPaths
{
    public const string DataLocationFile = "data-location.txt";
    public const string DataDirectoryName = "IntoFocus";
    public const string SingleInstanceName = @"Local\IntoFocus";
    public const string SupervisorInstanceName = @"Local\IntoFocus.Supervisor";
    public const string StartupValueName = "IntoFocus";

    public static string PrepareDataDirectory(
        string? processPath,
        string? localApplicationData = null)
    {
        try
        {
            var directory = ResolveDataDirectory(
                processPath,
                localApplicationData);
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(
                directory,
                $".write-test-{Guid.NewGuid():N}.tmp");
            using (File.Create(
                       probe,
                       1,
                       FileOptions.DeleteOnClose))
            {
            }
            return directory;
        }
        catch (Exception ex) when (
            ex is IOException or
                UnauthorizedAccessException or
                ArgumentException or
                NotSupportedException or
                System.Security.SecurityException)
        {
            throw new AppDataPathException(
                "The configured data directory is invalid or inaccessible.",
                ex);
        }
    }

    public static string ResolveDataDirectory(
        string? processPath,
        string? localApplicationData = null)
    {
        var executable = processPath ?? Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(executable) &&
            Path.GetDirectoryName(executable) is { } installDirectory)
        {
            var locationFile = Path.Combine(
                installDirectory,
                DataLocationFile);
            if (File.Exists(locationFile))
            {
                if (new FileInfo(locationFile).Length > 4096)
                    throw new AppDataPathException(
                        "The configured data directory file is too large.");
                var configured = File.ReadAllText(locationFile);
                if (configured.IndexOfAny(['\r', '\n']) >= 0 ||
                    !Path.IsPathRooted(configured))
                    throw new AppDataPathException(
                        "The configured data directory must be an absolute path.");
                return Path.GetFullPath(configured.Trim());
            }
        }

        var local = localApplicationData ??
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local, DataDirectoryName);
    }
}
