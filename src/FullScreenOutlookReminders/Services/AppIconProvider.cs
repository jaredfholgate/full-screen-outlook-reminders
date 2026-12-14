using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace FullScreenOutlookReminders.Services;

public static class AppIconProvider
{
    public static BitmapFrame? NormalWindowIcon => LoadWindowIcon("AppIcon.ico");

    public static Icon? PausedTrayIcon
    {
        get
        {
            using var stream = OpenPaused();
            return stream is null ? null : new Icon(stream);
        }
    }

    public static BitmapFrame? PausedWindowIcon
        => LoadWindowIcon("AppIconPaused.ico");

    private static BitmapFrame? LoadWindowIcon(string fileName)
    {
        using var stream = Open(fileName);
        if (stream is null) return null;
        var frame = BitmapFrame.Create(
            stream,
            BitmapCreateOptions.None,
            BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    private static Stream? OpenPaused() =>
        Open("AppIconPaused.ico");

    private static Stream? Open(string fileName) =>
        System.Windows.Application.GetResourceStream(
            new Uri(
                $"pack://application:,,,/Assets/{fileName}",
                UriKind.Absolute))?.Stream;
}
