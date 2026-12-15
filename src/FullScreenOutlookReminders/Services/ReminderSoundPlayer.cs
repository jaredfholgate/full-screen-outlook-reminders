using System.IO;
using System.Media;
using System.Windows;
using Microsoft.Win32;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Services;

public sealed class ReminderSoundPlayer : IDisposable
{
    private readonly CustomReminderSoundStore customStore;
    private readonly object playbackGate = new();
    private SoundPlayer? active;
    private Stream? activeStream;

    public ReminderSoundPlayer(string dataPath) =>
        customStore = new CustomReminderSoundStore(dataPath);

    public Task<WaveAudioInfo> ImportCustomAsync(string sourcePath) =>
        customStore.ImportAsync(sourcePath);

    public WaveAudioInfo ReadCustomInfo() =>
        customStore.ReadInfo();

    public bool HasCustomFile =>
        File.Exists(customStore.CustomPath);

    public string? UnavailableReason(string? choice)
    {
        var selected = ReminderSoundPolicy.Normalize(choice);
        if (selected == "Custom")
        {
            return HasCustomFile
                ? null
                : "Choose a custom WAV file before using this sound.";
        }
        return ReminderSoundPolicy.WindowsEventName(selected) is null
            ? null
            : ResolveSystemSound(selected).UnavailableReason;
    }

    public void Play(string? choice)
    {
        var selected = ReminderSoundPolicy.Normalize(choice);
        var content = Read(selected);
        WaveAudio.Parse(content);
        var stream = new MemoryStream(content);
        var next = new SoundPlayer(stream);
        next.Load();
        lock (playbackGate)
        {
            active?.Stop();
            active?.Dispose();
            activeStream?.Dispose();
            active = next;
            activeStream = stream;
        }
        next.Play();
    }

    private byte[] Read(string selected)
    {
        if (selected == "Custom")
        {
            customStore.ReadInfo();
            return File.ReadAllBytes(customStore.CustomPath);
        }
        if (ReminderSoundPolicy.WindowsEventName(selected) is not null)
        {
            var systemSound = ResolveSystemSound(selected);
            if (systemSound.FilePath is null)
            {
                throw new InvalidDataException(systemSound.UnavailableReason);
            }
            return File.ReadAllBytes(systemSound.FilePath);
        }
        var asset = ReminderSoundPolicy.BundledAsset(selected)!;
        using var resource = System.Windows.Application.GetResourceStream(
            new Uri(
                $"pack://application:,,,/Assets/Sounds/{asset}",
                UriKind.Absolute))?.Stream
            ?? throw new InvalidOperationException(
                $"The bundled sound {ReminderSoundPolicy.DisplayName(selected)} is unavailable.");
        using var output = new MemoryStream();
        resource.CopyTo(output);
        return output.ToArray();
    }

    private static SystemSoundResolution ResolveSystemSound(string choice)
    {
        var eventName = ReminderSoundPolicy.WindowsEventName(choice)!;
        var relativePath =
            $@"AppEvents\Schemes\Apps\.Default\{eventName}\.Current";
        string? registeredPath = null;
        using (var currentUser = Registry.CurrentUser.OpenSubKey(relativePath))
        {
            registeredPath = currentUser?.GetValue(null) as string;
        }
        if (string.IsNullOrWhiteSpace(registeredPath))
        {
            using var localMachine = Registry.LocalMachine.OpenSubKey(relativePath);
            registeredPath = localMachine?.GetValue(null) as string;
        }
        return SystemSoundPolicy.Resolve(choice, registeredPath, File.Exists);
    }

    public void Dispose()
    {
        lock (playbackGate)
        {
            active?.Stop();
            active?.Dispose();
            activeStream?.Dispose();
        }
    }
}
