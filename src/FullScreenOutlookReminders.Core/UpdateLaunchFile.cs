using System.Security.Cryptography;

namespace FullScreenOutlookReminders.Core;

public sealed class UpdateLaunchFile : IDisposable
{
    private const string Prefix = ".into-focus-update-";
    private readonly FileStream stream;

    private UpdateLaunchFile(string path, FileStream stream)
    {
        Path = path;
        this.stream = stream;
    }

    public string Path { get; }

    public static UpdateLaunchFile Create(
        string sourcePath,
        string trustedDirectory,
        string expectedHash)
    {
        var path = System.IO.Path.Combine(
            trustedDirectory,
            $"{Prefix}{Guid.NewGuid():N}.exe");
        try
        {
            File.Copy(sourcePath, path);
            var stream = File.Open(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            try
            {
                var actualHash = Convert.ToHexString(
                    SHA256.HashData(stream));
                if (!actualHash.Equals(
                        expectedHash,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "The copied update executable failed its final integrity check.");
                }
                stream.Position = 0;
                return new UpdateLaunchFile(path, stream);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }
        catch
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            throw;
        }
    }

    public static void TryCleanPrevious(string trustedDirectory)
    {
        foreach (var path in Directory.EnumerateFiles(
                     trustedDirectory,
                     $"{Prefix}*.exe"))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public void Dispose() => stream.Dispose();
}
