namespace FullScreenOutlookReminders.Core;

public sealed class CustomReminderSoundStore(string dataPath)
{
    public string CustomPath =>
        Path.Combine(dataPath, "sounds", "custom.wav");

    public async Task<WaveAudioInfo> ImportAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        await using var input = File.OpenRead(sourcePath);
        if (input.Length > WaveAudio.MaxCustomBytes)
            throw new InvalidDataException("The custom WAV file must be 5 MB or smaller.");
        await using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        var content = buffer.ToArray();
        var info = WaveAudio.Parse(content);
        var directory = Path.GetDirectoryName(CustomPath)!;
        Directory.CreateDirectory(directory);
        var temporary = CustomPath + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken);
            File.Move(temporary, CustomPath, overwrite: true);
            return info;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public WaveAudioInfo ReadInfo()
    {
        if (!File.Exists(CustomPath))
            throw new FileNotFoundException("Choose a custom WAV file before using it.", CustomPath);
        if (new FileInfo(CustomPath).Length > WaveAudio.MaxCustomBytes)
            throw new InvalidDataException("The custom WAV file must be 5 MB or smaller.");
        return WaveAudio.Parse(File.ReadAllBytes(CustomPath));
    }
}
