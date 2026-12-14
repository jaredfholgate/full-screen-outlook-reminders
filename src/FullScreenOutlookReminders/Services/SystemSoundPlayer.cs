using System.Media;

namespace FullScreenOutlookReminders.Services;

public static class SystemSoundPlayer
{
    public static void Play(string? choice)
    {
        var sound = Core.ReminderSoundPolicy.Normalize(choice) switch
        {
            "Asterisk" => SystemSounds.Asterisk,
            "Beep" => SystemSounds.Beep,
            "Hand" => SystemSounds.Hand,
            "Question" => SystemSounds.Question,
            _ => SystemSounds.Exclamation,
        };
        sound.Play();
    }
}
