namespace AgShell.Pty
{
    public sealed class PaneIoQueue : IDisposable
    {
        public const int ByteBudget = 1024 * 1024;
        public const int MaximumOperations = 1024;
        private readonly object sync = new object();
        private readonly Queue<WriteOperation> writes = new Queue<WriteOperation>();
        private readonly Action<string> write;
        private readonly Action<int, int, bool> resize;
        private (int Columns, int Rows, bool Repaint)? pendingSize;
        private bool running;
        private bool closed;
        private bool congested;
        private int operations;
        private long bytes;

        public PaneIoQueue(Action<string> write, Action<int, int, bool> resize)
        {
            this.write = write;
            this.resize = resize;
        }

        public event Action<string>? Rejected;
        public long PendingBytes { get { lock (sync) return bytes + (pendingSize is null ? 0 : 128); } }
        public int PendingOperations { get { lock (sync) return operations + (pendingSize is null ? 0 : 1); } }
        public long PeakBytes { get; private set; }

        public bool TryWrite(string text, out Task completion)
        {
            bool notify = false;
            lock (sync)
            {
                long cost = 2L * text.Length + 128;
                if (closed)
                {
                    completion = Task.FromCanceled(new CancellationToken(true));
                    return false;
                }
                if (cost > ByteBudget - 256 - bytes || operations >= MaximumOperations - 2)
                {
                    completion = Task.CompletedTask;
                    notify = !congested;
                    congested = true;
                }
                else
                {
                    congested = false;
                    WriteOperation operation = new WriteOperation(text, cost);
                    writes.Enqueue(operation);
                    bytes += cost;
                    operations++;
                    ObservePeak();
                    completion = operation.Completion.Task;
                    StartWorker();
                    return true;
                }
            }
            if (notify) Rejected?.Invoke("native-input-queue-full");
            return false;
        }

        public void Resize(int columns, int rows, bool repaint = false)
        {
            lock (sync)
            {
                if (closed) return;
                pendingSize = (columns, rows, repaint || pendingSize?.Repaint == true);
                ObservePeak();
                StartWorker();
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (closed) return;
                closed = true;
                pendingSize = null;
                while (writes.TryDequeue(out WriteOperation? operation))
                {
                    bytes -= operation.Cost;
                    operations--;
                    operation.Completion.TrySetCanceled();
                }
            }
        }

        private void ObservePeak() => PeakBytes = Math.Max(PeakBytes, bytes + (pendingSize is null ? 0 : 128));

        private void StartWorker()
        {
            if (running) return;
            running = true;
            _ = Task.Run(Run);
        }

        private void Run()
        {
            while (true)
            {
                WriteOperation? operation;
                (int Columns, int Rows, bool Repaint)? size;
                lock (sync)
                {
                    size = pendingSize;
                    pendingSize = null;
                    if (size is not null)
                    {
                        operation = null;
                        bytes += 128;
                        operations++;
                    }
                    else if (!writes.TryDequeue(out operation))
                    {
                        running = false;
                        return;
                    }
                }
                try
                {
                    if (size is { } dimensions) resize(dimensions.Columns, dimensions.Rows, dimensions.Repaint);
                    else write(operation!.Text);
                    operation?.Completion.TrySetResult();
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    operation?.Completion.TrySetException(ex);
                    Rejected?.Invoke("native-input-io-failed");
                }
                finally
                {
                    lock (sync)
                    {
                        bytes -= operation?.Cost ?? 128;
                        operations--;
                    }
                }
            }
        }

        private sealed record WriteOperation(string Text, long Cost)
        {
            public TaskCompletionSource Completion { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
