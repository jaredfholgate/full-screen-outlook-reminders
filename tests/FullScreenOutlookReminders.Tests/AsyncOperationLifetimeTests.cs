using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class AsyncOperationLifetimeTests
{
    [Fact]
    public void Dispose_DefersResourcesUntilActiveOperationExits()
    {
        var lifetime = new AsyncOperationLifetime();
        var resourcesDisposed = 0;

        Assert.True(lifetime.TryEnter());
        lifetime.Dispose(() => resourcesDisposed++);

        Assert.True(lifetime.CancellationToken.IsCancellationRequested);
        Assert.Equal(0, resourcesDisposed);
        Assert.False(lifetime.TryEnter());

        lifetime.Exit();

        Assert.Equal(1, resourcesDisposed);
    }

    [Fact]
    public void Dispose_WithoutActiveOperationDisposesExactlyOnce()
    {
        var lifetime = new AsyncOperationLifetime();
        var resourcesDisposed = 0;

        lifetime.Dispose(() => resourcesDisposed++);
        lifetime.Dispose(() => resourcesDisposed++);

        Assert.Equal(1, resourcesDisposed);
    }
}
