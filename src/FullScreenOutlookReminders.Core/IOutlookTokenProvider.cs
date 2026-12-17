namespace FullScreenOutlookReminders.Services;

public interface IOutlookTokenProvider : IDisposable
{
    string Host { get; }
    Task<string> GetTokenAsync();
    void Invalidate();
}
