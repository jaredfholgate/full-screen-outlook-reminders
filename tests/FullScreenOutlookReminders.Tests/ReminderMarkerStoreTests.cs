using FullScreenOutlookReminders.Core;

namespace FullScreenOutlookReminders.Tests;

public sealed class ReminderMarkerStoreTests
{
    [Fact]
    public async Task ClearUpcoming_RemovesFutureButPreservesPastSuppressions()
    {
        var root = Path.Combine(Path.GetTempPath(), "outlook-marker-tests", Guid.NewGuid().ToString("N"));
        var store = new ReminderMarkerStore(Path.Combine(root, "markers.json"));
        var now = DateTimeOffset.UtcNow;
        var past = "past";
        var future = "future";
        try
        {
            await store.MarkAsync(past, now.AddMinutes(-10), now.AddMinutes(20));
            await store.MarkAsync(future, now.AddMinutes(10), now.AddMinutes(40));

            await store.ClearUpcomingAsync(now);

            var markers = store.Current(now);
            Assert.Contains(ReminderMarkerStore.Hash(past), markers);
            Assert.DoesNotContain(ReminderMarkerStore.Hash(future), markers);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
