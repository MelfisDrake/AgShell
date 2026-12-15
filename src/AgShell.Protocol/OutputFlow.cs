using System.Globalization;
using System.Diagnostics;

namespace AgShell.Protocol
{
    public enum OutputAcknowledgement { Ignored, Accepted, Invalid }

    public sealed class OutputFlow
    {
        public const int Version = 1;
        public const int ChunkCharacters = 16 * 1024;
        public const int MaximumFrames = 16;
        public const long PayloadByteBudget = 512 * 1024;

        private readonly object sync = new object();
        private readonly Queue<Frame> frames = new Queue<Frame>();
        private TaskCompletionSource changed = NewSignal();
        private TaskCompletionSource drained = NewSignal();
        private long next;
        private long acknowledged;
        private long bytes;
        private long peakBytes;
        private int peakFrames;
        private bool closed;
        private bool reported;
        private bool watching;
        private readonly CancellationTokenSource abort = new CancellationTokenSource();

        public OutputFlow() { drained.SetResult(); }

        public event Action? Stalled;
        public long PendingBytes { get { lock (sync) { return bytes; } } }
        public long PeakBytes { get { lock (sync) { return peakBytes; } } }
        public int PendingFrames { get { lock (sync) { return frames.Count; } } }
        public int PeakFrames { get { lock (sync) { return peakFrames; } } }
        public Task Drained { get { lock (sync) { return drained.Task; } } }

        public bool TryReserve(int characters, out string? sequence)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(characters, 0);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(characters, ChunkCharacters);
            lock (sync)
            {
                sequence = null;
                if (closed || frames.Count == MaximumFrames || bytes + 2L * characters > PayloadByteBudget) return false;
                if (next == long.MaxValue) throw new InvalidOperationException("Output sequence exhausted");
                if (frames.Count == 0) drained = NewSignal();
                Frame frame = new Frame(++next, 2L * characters);
                frames.Enqueue(frame);
                if (!watching && !reported) { watching = true; _ = WatchAsync(); }
                bytes += frame.Bytes;
                peakBytes = Math.Max(peakBytes, bytes);
                peakFrames = Math.Max(peakFrames, frames.Count);
                sequence = frame.Number.ToString(CultureInfo.InvariantCulture);
                return true;
            }
        }

        public async Task<string?> ReserveAsync(int characters)
        {
            while (true)
            {
                Task waiting;
                lock (sync)
                {
                    if (closed) return null;
                    if (TryReserve(characters, out string? sequence)) return sequence;
                    waiting = changed.Task;
                }

                await waiting.ConfigureAwait(false);
            }
        }

        public void Publish(string sequence)
        {
            lock (sync)
            {
                foreach (Frame frame in frames)
                {
                    if (frame.Number.ToString(CultureInfo.InvariantCulture) == sequence)
                    {
                        frame.Published = true;
                        return;
                    }
                }
            }
        }

        public OutputAcknowledgement Acknowledge(string sequence)
        {
            lock (sync)
            {
                if (closed) return OutputAcknowledgement.Ignored;
                if (!long.TryParse(sequence, NumberStyles.None, CultureInfo.InvariantCulture, out long number) || number < 1 || number.ToString(CultureInfo.InvariantCulture) != sequence) return OutputAcknowledgement.Invalid;
                if (number <= acknowledged) return OutputAcknowledgement.Ignored;
                if (!frames.TryPeek(out Frame? frame) || frame.Number != number || !frame.Published) return OutputAcknowledgement.Invalid;
                frames.Dequeue();
                bytes -= frame.Bytes;
                acknowledged = number;
                Signal();
                if (frames.Count == 0) drained.TrySetResult();
                return OutputAcknowledgement.Accepted;
            }
        }

        public void Close()
        {
            lock (sync)
            {
                closed = true;
                abort.Cancel();
                frames.Clear();
                bytes = 0;
                Signal();
                drained.TrySetResult();
            }
        }

        private async Task WatchAsync()
        {
            try
            {
                while (true)
                {
                    TimeSpan remaining;
                    lock (sync)
                    {
                        if (frames.Count == 0 || reported) { watching = false; return; }
                        remaining = TimeSpan.FromSeconds(5) - Stopwatch.GetElapsedTime(frames.Peek().CreatedAt);
                        if (remaining <= TimeSpan.Zero) { reported = true; watching = false; }
                    }
                    if (remaining <= TimeSpan.Zero) { Stalled?.Invoke(); return; }
                    await Task.Delay(remaining < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : remaining, abort.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
        }

        private void Signal() { changed.TrySetResult(); changed = NewSignal(); }
        private static TaskCompletionSource NewSignal() => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        private sealed class Frame(long number, long bytes)
        {
            public long Number { get; } = number;
            public long Bytes { get; } = bytes;
            public bool Published { get; set; }
            public long CreatedAt { get; } = Stopwatch.GetTimestamp();
        }
    }
}
