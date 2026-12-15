using System.Runtime.InteropServices;

namespace FullScreenOutlookReminders.Core;

public static class UpdateArchitecture
{
    public static string RuntimeIdentifier(Architecture? osArchitecture = null) =>
        (osArchitecture ?? RuntimeInformation.OSArchitecture) switch
        {
            Architecture.X64 => "win-x64",
            Architecture.Arm64 => "win-arm64",
            var unsupported => throw new PlatformNotSupportedException(
                $"Into Focus does not publish an update for Windows {unsupported}."),
        };

    public static string ArchiveAsset(Architecture? osArchitecture = null) =>
        $"FullScreenOutlookReminders-{RuntimeIdentifier(osArchitecture)}.zip";

    public static string ChecksumAsset(Architecture? osArchitecture = null) =>
        $"FullScreenOutlookReminders-{RuntimeIdentifier(osArchitecture)}.sha256";
}
