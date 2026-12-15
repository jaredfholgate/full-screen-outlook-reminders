namespace FullScreenOutlookReminders.Core;

public sealed class AsyncOperationLifetime
{
    private readonly object sync = new();
    private readonly CancellationTokenSource cancellation = new();
    private Action? disposeResources;
    private int activeOperations;
    private bool cancellationRequested;
    private bool disposed;
    private bool resourcesDisposed;

    public CancellationToken CancellationToken => cancellation.Token;

    public bool TryEnter()
    {
        lock (sync)
        {
            if (disposed) return false;
            activeOperations++;
            return true;
        }
    }

    public void Exit()
    {
        lock (sync)
        {
            if (activeOperations == 0)
                throw new InvalidOperationException(
                    "No asynchronous operation is active.");
            activeOperations--;
        }
        DisposeResourcesIfReady();
    }

    public void Dispose(Action disposeResources)
    {
        ArgumentNullException.ThrowIfNull(disposeResources);
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            this.disposeResources = disposeResources;
        }
        cancellation.Cancel();
        lock (sync)
        {
            cancellationRequested = true;
        }
        DisposeResourcesIfReady();
    }

    private void DisposeResourcesIfReady()
    {
        Action? action = null;
        lock (sync)
        {
            if (!disposed ||
                !cancellationRequested ||
                activeOperations != 0 ||
                resourcesDisposed)
            {
                return;
            }
            resourcesDisposed = true;
            action = disposeResources;
            disposeResources = null;
        }
        try
        {
            action?.Invoke();
        }
        finally
        {
            cancellation.Dispose();
        }
    }
}
