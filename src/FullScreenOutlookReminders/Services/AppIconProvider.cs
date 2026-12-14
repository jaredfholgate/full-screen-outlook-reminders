using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace FullScreenOutlookReminders.Services;

public static class AppIconProvider
{
    public static Icon? PausedTrayIcon
    {
        get
        {
            using var stream = OpenPaused();
            return stream is null ? null : new Icon(stream);
        }
    }

    public static BitmapFrame? PausedWindowIcon
    {
        get
        {
            using var stream = OpenPaused();
            if (stream is null) return null;
            var frame = BitmapFrame.Create(
                stream,
                BitmapCreateOptions.None,
                BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
    }

    private static Stream? OpenPaused() =>
        System.Windows.Application.GetResourceStream(
            new Uri(
                "pack://application:,,,/Assets/AppIconPaused.ico",
                UriKind.Absolute))?.Stream;
}
