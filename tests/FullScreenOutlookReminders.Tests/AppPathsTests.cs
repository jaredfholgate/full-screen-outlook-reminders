using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void ResolveDataDirectory_DefaultsToProductFolder()
    {
        var root = NewDirectory();
        var executable = Path.Combine(root, "install", "IntoFocus.exe");

        try
        {
            var actual = AppPaths.ResolveDataDirectory(executable, root);

            Assert.Equal(
                Path.Combine(root, AppPaths.DataDirectoryName),
                actual);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveDataDirectory_ReadsSavedAbsolutePath()
    {
        var root = NewDirectory();
        var install = Path.Combine(root, "install");
        var data = Path.Combine(root, "custom data");
        Directory.CreateDirectory(install);
        File.WriteAllText(
            Path.Combine(install, AppPaths.DataLocationFile),
            data);

        try
        {
            var actual = AppPaths.ResolveDataDirectory(
                Path.Combine(install, "IntoFocus.exe"),
                root);

            Assert.Equal(data, actual);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ResolveDataDirectory_RejectsRelativeSavedPath()
    {
        var root = NewDirectory();
        var install = Path.Combine(root, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(
            Path.Combine(install, AppPaths.DataLocationFile),
            "relative-data");

        try
        {
            Assert.Throws<AppDataPathException>(
                () => AppPaths.ResolveDataDirectory(
                    Path.Combine(install, "IntoFocus.exe"),
                    root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void PrepareDataDirectory_CreatesWritableCustomFolder()
    {
        var root = NewDirectory();
        var install = Path.Combine(root, "install");
        var data = Path.Combine(root, "custom-data");
        Directory.CreateDirectory(install);
        File.WriteAllText(
            Path.Combine(install, AppPaths.DataLocationFile),
            data);

        try
        {
            var actual = AppPaths.PrepareDataDirectory(
                Path.Combine(install, "IntoFocus.exe"),
                root);

            Assert.Equal(data, actual);
            Assert.True(Directory.Exists(data));
            Assert.Empty(Directory.GetFiles(data, ".write-test-*"));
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
            "into-focus-path-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
