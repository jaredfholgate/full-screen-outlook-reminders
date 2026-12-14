namespace FullScreenOutlookReminders.Core;

public sealed record WaveAudioInfo(
    TimeSpan Duration,
    int SampleRate,
    int Channels,
    int BitsPerSample);

public static class WaveAudio
{
    public const int MaxCustomBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(50);

    public static WaveAudioInfo Parse(byte[] content)
    {
        if (content.Length < 44)
            throw new InvalidDataException("The WAV file is incomplete.");
        if (!Matches(content, 0, "RIFF") || !Matches(content, 8, "WAVE"))
            throw new InvalidDataException("Select a valid PCM WAV file.");
        var format = 0;
        var channels = 0;
        var sampleRate = 0;
        var blockAlign = 0;
        var bitsPerSample = 0;
        var dataBytes = 0;
        var position = 12;
        while (position + 8 <= content.Length)
        {
            var length = ReadInt32(content, position + 4);
            if (length < 0 || position + 8 + length > content.Length)
                throw new InvalidDataException("The WAV file is truncated.");
            if (Matches(content, position, "fmt "))
            {
                if (length < 16)
                    throw new InvalidDataException("The WAV format header is incomplete.");
                format = ReadInt16(content, position + 8);
                channels = ReadInt16(content, position + 10);
                sampleRate = ReadInt32(content, position + 12);
                blockAlign = ReadInt16(content, position + 20);
                bitsPerSample = ReadInt16(content, position + 22);
            }
            else if (Matches(content, position, "data"))
            {
                dataBytes = length;
            }
            position += 8 + length + (length % 2);
        }
        if (format != 1 || channels is < 1 or > 2 ||
            sampleRate is < 8000 or > 48000 ||
            bitsPerSample != 16 ||
            blockAlign != channels * 2 ||
            dataBytes <= 0)
        {
            throw new InvalidDataException(
                "Use a mono or stereo 16-bit PCM WAV file at 8-48 kHz.");
        }
        var duration = TimeSpan.FromSeconds(
            dataBytes / (double)(sampleRate * blockAlign));
        if (duration < MinDuration || duration > MaxDuration)
            throw new InvalidDataException(
                "The WAV duration must be between 0.05 and 30 seconds.");
        return new WaveAudioInfo(duration, sampleRate, channels, bitsPerSample);
    }

    private static bool Matches(byte[] content, int offset, string expected)
    {
        if (offset + expected.Length > content.Length) return false;
        return !expected.Where((value, index) =>
            content[offset + index] != value).Any();
    }

    private static short ReadInt16(byte[] content, int offset) =>
        (short)(content[offset] | (content[offset + 1] << 8));

    private static int ReadInt32(byte[] content, int offset) =>
        content[offset] |
        (content[offset + 1] << 8) |
        (content[offset + 2] << 16) |
        (content[offset + 3] << 24);
}
