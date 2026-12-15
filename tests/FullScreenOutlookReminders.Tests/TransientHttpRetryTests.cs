using System.Net;
using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class TransientHttpRetryTests
{
    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public void RetryPolicy_RetriesOnlyTransientStatuses(
        HttpStatusCode status)
    {
        Assert.True(TransientHttpRetryPolicy.IsTransient(status));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public void RetryPolicy_DoesNotRetryPermanentStatuses(
        HttpStatusCode status)
    {
        Assert.False(TransientHttpRetryPolicy.IsTransient(status));
    }

    [Fact]
    public void RetryPolicy_UsesCappedServerRetryAfter()
    {
        Assert.Equal(
            TimeSpan.FromSeconds(1),
            TransientHttpRetryPolicy.Delay(
                1,
                TimeSpan.FromSeconds(1)));
        Assert.Equal(
            TransientHttpRetryPolicy.MaximumDelay,
            TransientHttpRetryPolicy.Delay(
                3,
                TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task RetryPolicy_RetriesThenReturnsSuccess()
    {
        var attempts = 0;

        var response = await TransientHttpRetryPolicy.SendAsync(
            _ =>
            {
                attempts++;
                return Task.FromResult(
                    new HttpResponseMessage(
                        attempts == 1
                            ? HttpStatusCode.ServiceUnavailable
                            : HttpStatusCode.OK));
            },
            CancellationToken.None);

        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task RetryPolicy_ExhaustsTransientFailures()
    {
        var attempts = 0;

        var response = await TransientHttpRetryPolicy.SendAsync(
            _ =>
            {
                attempts++;
                return Task.FromResult(
                    new HttpResponseMessage(
                        HttpStatusCode.ServiceUnavailable));
            },
            CancellationToken.None);

        response.Dispose();
        Assert.Equal(TransientHttpRetryPolicy.MaximumAttempts, attempts);
    }
}
