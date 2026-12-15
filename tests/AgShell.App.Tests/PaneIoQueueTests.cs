using AgShell.Pty;
using System.Collections.Concurrent;

namespace AgShell.App.Tests
{
    public sealed class PaneIoQueueTests
    {
        [Fact]
        public async Task BlockedPhysicalWriteHasFiniteAdmissionAndCoalescedRepaint()
        {
            using ManualResetEventSlim release = new ManualResetEventSlim();
            TaskCompletionSource entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ConcurrentQueue<string> written = new ConcurrentQueue<string>();
            ConcurrentQueue<(int, int, bool)> resized = new ConcurrentQueue<(int, int, bool)>();
            using PaneIoQueue queue = new PaneIoQueue(text =>
            {
                entered.TrySetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
                written.Enqueue(text);
            }, (columns, rows, repaint) => resized.Enqueue((columns, rows, repaint)));
            try
            {
                string text = new string('я', 16384) + "😀\u001b[0m";
                Assert.True(queue.TryWrite(text, out Task first));
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                List<Task> accepted = new List<Task> { first };
                int rejected = 0;
                queue.Rejected += reason => { Assert.Equal("native-input-queue-full", reason); rejected++; };
                while (queue.TryWrite(text, out Task completion)) accepted.Add(completion);
                for (int i = 0; i < 100; i++) Assert.False(queue.TryWrite(text, out _));
                Assert.Equal(1, rejected);
                for (int i = 0; i < 1000; i++) queue.Resize(80 + i, 30 + i, i == 0);
                Assert.False(first.IsCompleted);
                Assert.InRange(queue.PendingBytes, 1, PaneIoQueue.ByteBudget);
                Assert.InRange(queue.PendingOperations, 1, PaneIoQueue.MaximumOperations);
                release.Set();
                await Task.WhenAll(accepted).WaitAsync(TimeSpan.FromSeconds(5));
                await Until(() => queue.PendingOperations == 0);
                Assert.Equal(accepted.Count, written.Count);
                Assert.All(written, actual => Assert.Equal(text, actual));
                Assert.Equal(new[] { (1079, 1029, true) }, resized.ToArray());
                Assert.Equal(0, queue.PendingBytes);
            }
            finally { release.Set(); }
        }

        [Fact]
        public async Task CloseCancelsOnlyQueuedWorkAndKeepsActiveWorkCharged()
        {
            using ManualResetEventSlim release = new ManualResetEventSlim();
            TaskCompletionSource entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using PaneIoQueue queue = new PaneIoQueue(_ => { entered.TrySetResult(); Assert.True(release.Wait(TimeSpan.FromSeconds(10))); }, (_, _, _) => { });
            using PaneIoQueue other = new PaneIoQueue(_ => { }, (_, _, _) => { });
            try
            {
                Assert.True(queue.TryWrite("active", out Task active));
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.True(queue.TryWrite("queued", out Task queued));
                queue.Dispose();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
                Assert.False(active.IsCompleted);
                Assert.Equal(140, queue.PendingBytes);
                Assert.True(other.TryWrite("other", out Task healthy));
                await healthy.WaitAsync(TimeSpan.FromSeconds(5));
                release.Set();
                await active.WaitAsync(TimeSpan.FromSeconds(5));
                await Until(() => queue.PendingBytes == 0);
                Assert.False(queue.TryWrite("closed", out Task cancelled));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
            }
            finally { release.Set(); }
        }

        private static async Task Until(Func<bool> condition)
        {
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!condition()) await Task.Delay(1, timeout.Token);
        }
    }
}
