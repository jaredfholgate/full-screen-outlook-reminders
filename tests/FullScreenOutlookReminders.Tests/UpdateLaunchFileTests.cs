using System.Security.Cryptography;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class UpdateLaunchFileTests
{
    [Fact]
    public void Create_RehashesCopyInTrustedDirectoryAndLocksIt()
    {
        var root = NewDirectory();
        var source = Path.Combine(root, "staged.exe");
        var content = "verified executable"u8.ToArray();
        File.WriteAllBytes(source, content);
        var trusted = Path.Combine(root, "trusted");
        Directory.CreateDirectory(trusted);

        try
        {
            using var launcher = UpdateLaunchFile.Create(
                source,
                trusted,
                Convert.ToHexString(SHA256.HashData(content)));

            Assert.Equal(
                Path.GetFullPath(trusted),
                Path.GetDirectoryName(launcher.Path));
            Assert.Equal(content, File.ReadAllBytes(launcher.Path));
            Assert.ThrowsAny<IOException>(() => File.Open(
                launcher.Path,
                FileMode.Open,
                FileAccess.Write,
                FileShare.ReadWrite));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Create_RejectsTamperedSourceWithoutExecutingIt()
    {
        var root = NewDirectory();
        var source = Path.Combine(root, "staged.exe");
        File.WriteAllText(source, "tampered");
        var trusted = Path.Combine(root, "trusted");
        Directory.CreateDirectory(trusted);

        try
        {
            Assert.Throws<InvalidDataException>(
                () => UpdateLaunchFile.Create(
                    source,
                    trusted,
                    new string('0', 64)));
            Assert.Empty(Directory.GetFiles(trusted));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "into-focus-update-launch-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
