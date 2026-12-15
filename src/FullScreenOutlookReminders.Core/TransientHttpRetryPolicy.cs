using System.Net;

namespace FullScreenOutlookReminders.Core;

public static class TransientHttpRetryPolicy
{
    public const int MaximumAttempts = 3;
    public static readonly TimeSpan MaximumDelay = TimeSpan.FromSeconds(10);

    public static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode is
            HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests or
            >= HttpStatusCode.InternalServerError;

    public static TimeSpan Delay(
        int completedAttempts,
        TimeSpan? retryAfter = null)
    {
        var fallback = TimeSpan.FromSeconds(
            Math.Pow(2, Math.Max(0, completedAttempts - 1)));
        if (retryAfter is not { } requested || requested <= TimeSpan.Zero)
            return fallback < MaximumDelay ? fallback : MaximumDelay;
        return requested < MaximumDelay ? requested : MaximumDelay;
    }

    public static async Task<HttpResponseMessage> SendAsync(
        Func<CancellationToken, Task<HttpResponseMessage>> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await operation(cancellationToken);
            }
            catch (HttpRequestException)
                when (attempt < MaximumAttempts)
            {
                await Task.Delay(
                    Delay(attempt),
                    cancellationToken);
                continue;
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested &&
                      attempt < MaximumAttempts)
            {
                await Task.Delay(
                    Delay(attempt),
                    cancellationToken);
                continue;
            }
            if (IsTransient(response.StatusCode) &&
                attempt < MaximumAttempts)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta ??
                    response.Headers.RetryAfter?.Date -
                        DateTimeOffset.UtcNow;
                var delay = Delay(attempt, retryAfter);
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
                continue;
            }
            return response;
        }
    }
}
