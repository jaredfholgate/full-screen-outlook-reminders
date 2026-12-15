using System.Security.Cryptography;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ReminderSoundTests
{
    [Fact]
    public void BundledSounds_AreValidAndDistinct()
    {
        var names = new[] { "BrightChime.wav", "TwoNoteChime.wav", "SoftPulse.wav" };
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Sounds", name);
            var content = File.ReadAllBytes(path);

            var info = WaveAudio.Parse(content);

            Assert.InRange(info.Duration.TotalSeconds, 0.05, 30);
            Assert.True(hashes.Add(Convert.ToHexString(SHA256.HashData(content))));
        }
    }

    [Theory]
    [InlineData("BrightChime.wav")]
    [InlineData("TwoNoteChime.wav")]
    [InlineData("SoftPulse.wav")]
    public void BundledSounds_HaveSafeContinuousWaveforms(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Sounds", name);
        var samples = ReadPcmSamples(File.ReadAllBytes(path));
        var peak = samples.Max(Math.Abs);
        var rootMeanSquare = Math.Sqrt(
            samples.Average(sample => sample * (double)sample));

        Assert.InRange(peak, 5000, 22000);
        Assert.InRange(rootMeanSquare, 500, 10000);
        Assert.InRange(Math.Abs(samples[0]), 0, 1);
        Assert.InRange(Math.Abs(samples[^1]), 0, 1);
        Assert.InRange(
            samples.Zip(samples.Skip(1), (left, right) => Math.Abs(right - left)).Max(),
            0,
            7000);
    }

    [Fact]
    public async Task ImportCustomSound_ReplacesOnlyWithValidWav()
    {
        var root = NewDirectory();
        var store = new CustomReminderSoundStore(root);
        var source = Path.Combine(root, "source.wav");
        try
        {
            await File.WriteAllBytesAsync(source, PcmWave(0.2, 440));
            await store.ImportAsync(source);
            var original = await File.ReadAllBytesAsync(store.CustomPath);

            await File.WriteAllTextAsync(source, "not a wav");
            await Assert.ThrowsAsync<InvalidDataException>(() => store.ImportAsync(source));

            Assert.Equal(original, await File.ReadAllBytesAsync(store.CustomPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void WaveAudio_RejectsUnsupportedOrOverlongAudio()
    {
        var unsupported = PcmWave(0.2, 440, bitsPerSample: 8);
        Assert.Throws<InvalidDataException>(() => WaveAudio.Parse(unsupported));
        Assert.Throws<InvalidDataException>(() => WaveAudio.Parse(PcmWave(31, 440)));
    }

    [Theory]
    [InlineData("Exclamation", "BrightChime")]
    [InlineData("Asterisk", "TwoNoteChime")]
    [InlineData("Beep", "SoftPulse")]
    [InlineData("Hand", "BrightChime")]
    [InlineData("Question", "BrightChime")]
    [InlineData("WindowsCalendarReminder", "WindowsCalendarReminder")]
    [InlineData("WindowsNewEmail", "WindowsNewEmail")]
    [InlineData("Custom", "Custom")]
    [InlineData("unknown", "BrightChime")]
    public void LegacySoundNames_MigrateToBundledChoices(
        string previous,
        string expected) =>
        Assert.Equal(expected, ReminderSoundPolicy.Normalize(previous));

    [Fact]
    public void DefaultSettings_UseWindowsCalendarReminder()
    {
        Assert.Equal(
            ReminderSoundPolicy.Default,
            ReminderSoundPolicy.Normalize(null));
        Assert.Equal(
            ReminderSoundPolicy.Default,
            AppSettings.Normalize(null).ReminderSound);
    }

    [Theory]
    [InlineData("BrightChime")]
    [InlineData("TwoNoteChime")]
    [InlineData("SoftPulse")]
    [InlineData("WindowsNewEmail")]
    [InlineData("Custom")]
    public void ExistingSavedSoundChoice_RemainsUnchanged(string saved) =>
        Assert.Equal(
            saved,
            AppSettings.Normalize(
                new AppSettings { ReminderSound = saved }).ReminderSound);

    [Theory]
    [InlineData(
        "WindowsCalendarReminder",
        "Notification.Reminder",
        "Windows calendar reminder")]
    [InlineData(
        "WindowsNewEmail",
        "Notification.Mail",
        "Windows new email notification")]
    public void WindowsSoundChoicesUseRegisteredSystemEvents(
        string choice,
        string eventName,
        string displayName)
    {
        Assert.Equal(eventName, ReminderSoundPolicy.WindowsEventName(choice));
        Assert.Equal(displayName, ReminderSoundPolicy.DisplayName(choice));
    }

    [Fact]
    public void SystemSoundResolutionAcceptsAvailableWav()
    {
        var result = SystemSoundPolicy.Resolve(
            "WindowsCalendarReminder",
            " \"C:\\Windows\\Media\\calendar.wav\" ",
            path => path.EndsWith(
                "calendar.wav",
                StringComparison.OrdinalIgnoreCase));

        Assert.True(result.IsAvailable);
        Assert.Equal(@"C:\Windows\Media\calendar.wav", result.FilePath);
        Assert.Null(result.UnavailableReason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SystemSoundResolutionReportsMissingRegistration(string? path)
    {
        var result = SystemSoundPolicy.Resolve(
            "WindowsCalendarReminder",
            path,
            _ => true);

        Assert.False(result.IsAvailable);
        Assert.Contains("not configured", result.UnavailableReason);
    }

    [Fact]
    public void SystemSoundResolutionRejectsUnavailableFile()
    {
        var result = SystemSoundPolicy.Resolve(
            "WindowsNewEmail",
            @"C:\Windows\Media\missing.wav",
            _ => false);

        Assert.False(result.IsAvailable);
        Assert.Contains("unavailable", result.UnavailableReason);
    }

    private static byte[] PcmWave(
        double seconds,
        double frequency,
        int bitsPerSample = 16)
    {
        const int sampleRate = 22050;
        var sampleCount = (int)(sampleRate * seconds);
        var bytesPerSample = bitsPerSample / 8;
        var dataBytes = sampleCount * bytesPerSample;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * bytesPerSample);
        writer.Write((short)bytesPerSample);
        writer.Write((short)bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        for (var index = 0; index < sampleCount; index++)
        {
            var sample = Math.Sin(2 * Math.PI * frequency * index / sampleRate);
            if (bitsPerSample == 8)
                writer.Write((byte)(128 + sample * 100));
            else
                writer.Write((short)(sample * 10000));
        }
        return output.ToArray();
    }

    private static short[] ReadPcmSamples(byte[] content)
    {
        var info = WaveAudio.Parse(content);
        Assert.Equal(1, info.Channels);
        Assert.Equal(16, info.BitsPerSample);
        Assert.Equal(44100, info.SampleRate);

        using var stream = new MemoryStream(content);
        using var reader = new BinaryReader(stream);
        stream.Position = 12;
        while (stream.Position + 8 <= stream.Length)
        {
            var id = new string(reader.ReadChars(4));
            var length = reader.ReadInt32();
            if (id == "data")
            {
                return Enumerable.Range(0, length / 2)
                    .Select(_ => reader.ReadInt16())
                    .ToArray();
            }
            stream.Position += length + (length % 2);
        }
        throw new InvalidDataException("The WAV data chunk is missing.");
    }

    private static string NewDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "into-focus-sound-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
