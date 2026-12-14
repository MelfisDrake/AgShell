using System.Text;
using AgShell.Protocol;

namespace AgShell.Live
{
    internal sealed class PeerOutput
    {
        internal const long ByteBudget = 64L * 1024 * 1024;
        internal const int ChunkCharacters = 16 * 1024;
        internal const int FrameCharacters = 128 * 1024;
        internal const int AtomicCharacters = 4 * 1024 * 1024;
        internal const int AllocationOverhead = 96;
        internal static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);

        private readonly object sync = new object();
        private readonly LinkedList<byte[]> queue = new LinkedList<byte[]>();
        private readonly SemaphoreSlim ready = new SemaphoreSlim(0);
        private readonly CancellationTokenSource abort = new CancellationTokenSource();
        private readonly Stream transport;
        private readonly Action disconnected;
        private readonly long budget;
        private readonly TimeSpan timeout;
        private bool completed;
        private bool failed;
        private long pendingBytes;
        private long peakBytes;

        public PeerOutput(Stream transport, Action disconnected, long budget = ByteBudget, TimeSpan? timeout = null)
        {
            this.transport = transport;
            this.disconnected = disconnected;
            this.budget = budget;
            this.timeout = timeout ?? WriteTimeout;
        }

        internal long PendingBytes { get { lock (sync) { return pendingBytes; } } }
        internal long PeakBytes { get { lock (sync) { return peakBytes; } } }

        public void Send(LiveMessage message)
        {
            lock (sync)
            {
                if (completed)
                {
                    return;
                }

                if (message.Op == "output" && message.Data is string data && data.Length > ChunkCharacters)
                {
                    for (int offset = 0; offset < data.Length;)
                    {
                        int length = Math.Min(ChunkCharacters, data.Length - offset);
                        if (offset + length < data.Length && char.IsHighSurrogate(data[offset + length - 1]))
                        {
                            length--;
                        }

                        if (!Enqueue(message with { Data = data.Substring(offset, length) }))
                        {
                            return;
                        }

                        offset += length;
                    }
                }
                else
                {
                    Enqueue(message);
                }
            }
        }

        private bool Enqueue(LiveMessage message)
        {
            long characters = (long)message.Op.Length + (message.Id?.Length ?? 0) + (message.Data?.Length ?? 0) + (message.Lead?.Length ?? 0);
            characters += message.Panes?.Sum(pane => (long)pane.Id.Length + (pane.Build?.Length ?? 0) + (pane.Cwd?.Length ?? 0) + 256) ?? 0;
            int limit = message.Op == "output" ? FrameCharacters : AtomicCharacters;
            if (characters > limit || message.Env is not null || message.Pids is not null || message.CommandLine is not null || message.Cwd is not null || message.To is not null)
            {
                Fail();
                return false;
            }

            string line = LiveJson.Serialize(message);
            int bytes = Encoding.UTF8.GetByteCount(line) + 1;
            long retained = bytes + AllocationOverhead;
            if (retained > budget - pendingBytes)
            {
                Fail();
                return false;
            }

            byte[] payload = new byte[bytes];
            Encoding.UTF8.GetBytes(line, payload);
            payload[^1] = (byte)'\n';
            pendingBytes += retained;
            peakBytes = Math.Max(peakBytes, pendingBytes);
            queue.AddLast(payload);
            ready.Release();
            return true;
        }

        private void Fail()
        {
            completed = true;
            if (!failed)
            {
                failed = true;
                ThreadPool.QueueUserWorkItem(_ => abort.Cancel());
            }

            while (queue.First is { } node)
            {
                pendingBytes -= node.Value.LongLength + AllocationOverhead;
                queue.RemoveFirst();
            }

            // The producer schedules cancellation; transport disposal belongs to the writer.
            ready.Release();
        }

        public void Close()
        {
            lock (sync)
            {
                if (!completed)
                {
                    completed = true;
                    abort.CancelAfter(timeout);
                    ready.Release();
                }
            }
        }

        public async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    await ready.WaitAsync(abort.Token);
                    byte[]? payload;
                    lock (sync)
                    {
                        if (failed)
                        {
                            return;
                        }

                        payload = queue.First?.Value;
                        if (payload is not null)
                        {
                            queue.RemoveFirst();
                        }
                        else if (completed)
                        {
                            return;
                        }
                    }

                    if (payload is null)
                    {
                        continue;
                    }

                    Task? inFlight = null;
                    try
                    {
                        using CancellationTokenSource write = CancellationTokenSource.CreateLinkedTokenSource(abort.Token);
                        write.CancelAfter(timeout);
                        inFlight = transport.WriteAsync(payload, write.Token).AsTask();
                        await inFlight.WaitAsync(timeout, abort.Token);
                        await transport.FlushAsync(write.Token).WaitAsync(timeout, abort.Token);
                    }
                    catch
                    {
                        transport.Dispose();
                        if (inFlight is not null && !inFlight.IsCompleted)
                        {
                            try
                            {
                                await inFlight.WaitAsync(timeout);
                            }
                            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or TimeoutException)
                            {
                            }
                        }

                        throw;
                    }
                    finally
                    {
                        if (inFlight is null || inFlight.IsCompleted)
                        {
                            Release(payload);
                        }
                        else
                        {
                            _ = inFlight.ContinueWith(finished =>
                            {
                                _ = finished.Exception;
                                Release(payload);
                            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        }
                    }
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or TimeoutException)
            {
            }
            finally
            {
                lock (sync)
                {
                    Fail();
                }

                try
                {
                    transport.Dispose();
                }
                finally
                {
                    disconnected();
                }
            }
        }

        private void Release(byte[] payload)
        {
            lock (sync)
            {
                pendingBytes -= payload.LongLength + AllocationOverhead;
            }
        }
    }
}
