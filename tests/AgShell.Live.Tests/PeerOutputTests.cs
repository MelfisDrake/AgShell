using System.Text;
using AgShell.Protocol;
using Xunit.Abstractions;

namespace AgShell.Live.Tests
{
    public sealed class PeerOutputTests
    {
        private readonly ITestOutputHelper output;

        public PeerOutputTests(ITestOutputHelper output)
        {
            this.output = output;
            output.WriteLine(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
        }

        [Fact]
        public async Task SlowPeerIsDetachedWithinByteBudgetWhileHealthySequenceIsLossless()
        {
            using GateStream slow = new GateStream();
            using RecordingStream healthy = new RecordingStream();
            using CancellationTokenSource deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            int detached = 0;
            PeerOutput blocked = new PeerOutput(slow, () => Interlocked.Increment(ref detached), timeout: Timeout.InfiniteTimeSpan);
            PeerOutput reader = new PeerOutput(healthy, () => { });
            Task stalled = blocked.RunAsync();
            Task draining = reader.RunAsync();
            const int frames = 4096;
            const int characters = PeerOutput.ChunkCharacters;
            long submittedBytes = 0;
            for (int index = 0; index < frames; index++)
            {
                string data = index.ToString("D6") + new string('x', characters - 6);
                LiveMessage message = new LiveMessage { Op = "output", Id = "pane", Data = data };
                submittedBytes += Encoding.UTF8.GetByteCount(LiveJson.Serialize(message)) + 1;
                blocked.Send(message);
                reader.Send(message);
                await healthy.Written.WaitAsync(deadline.Token);
                if (index == 0)
                {
                    await slow.Entered.Task.WaitAsync(deadline.Token);
                }
            }

            reader.Close();
            await Task.WhenAll(stalled, draining).WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, detached);
            Assert.Equal(frames, healthy.Count);
            Assert.Equal(0, blocked.PendingBytes);
            Assert.InRange(blocked.PeakBytes, PeerOutput.ByteBudget - 2 * characters, PeerOutput.ByteBudget);
            Assert.True(slow.Disposed);
            output.WriteLine("frames={0}; data UTF16 chars/frame={1}; submitted UTF8 bytes={2}; slow peak retained bytes={3}; budget={4}; healthy frames={5}; final pending={6}",
                frames, characters, submittedBytes, blocked.PeakBytes, PeerOutput.ByteBudget, healthy.Count, blocked.PendingBytes);
        }

        [Fact]
        public async Task LargeSnapshotIsChunkedWholeWithSurrogatePairsAndControlSequencesIntact()
        {
            using MemoryStream stream = new MemoryStream();
            PeerOutput peer = new PeerOutput(stream, () => { });
            StringBuilder snapshot = new StringBuilder();
            for (int row = 0; row < 10000; row++)
            {
                for (int column = 0; column < 120; column++)
                {
                    snapshot.Append("\u001b[38;2;120;20;30mA");
                }

                snapshot.Append("😀\u001b[0m\r\n");
            }

            string state = snapshot.ToString();
            peer.Send(new LiveMessage { Op = "output", Id = "pane", Data = state });
            Assert.InRange(peer.PendingBytes, 5_000_000, PeerOutput.ByteBudget);
            peer.Close();
            await peer.RunAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(stream.TryGetBuffer(out ArraySegment<byte> buffered));
            using MemoryStream payload = new MemoryStream(buffered.Array!, buffered.Offset, buffered.Count, writable: false);
            using StreamReader reader = new StreamReader(payload, Encoding.UTF8);
            int received = 0;
            while (await reader.ReadLineAsync() is string line)
            {
                string data = LiveJson.Parse(line)!.Data!;
                Assert.InRange(data.Length, 1, PeerOutput.ChunkCharacters);
                Assert.True(state.AsSpan(received, data.Length).SequenceEqual(data.AsSpan()));
                received += data.Length;
            }

            Assert.Equal(state.Length, received);
            Assert.Equal(0, peer.PendingBytes);
            output.WriteLine("snapshot UTF16 characters={0}; queued UTF8 bytes plus allocations={1}", state.Length, peer.PeakBytes);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CloseAndWriteDeadlineFinishEvenWhenWriteIgnoresCancellation(bool close)
        {
            using GateStream stream = new GateStream(ignoreCancellation: true);
            int detached = 0;
            PeerOutput peer = new PeerOutput(stream, () => detached++, timeout: TimeSpan.FromMilliseconds(100));
            peer.Send(new LiveMessage { Op = "output", Data = "pending" });
            Task writing = peer.RunAsync();
            await stream.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (close) peer.Close();
            await writing.WaitAsync(TimeSpan.FromSeconds(3));
            await stream.Exited.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, detached);
            Assert.Equal(0, peer.PendingBytes);
        }

        [Fact]
        public async Task WriteErrorAndOversizedAtomicFrameDetachOnlyOnce()
        {
            foreach (bool oversized in new[] { false, true })
            {
                using GateStream stream = new GateStream(fail: true);
                int detached = 0;
                PeerOutput peer = new PeerOutput(stream, () => detached++);
                peer.Send(new LiveMessage { Op = oversized ? "screen" : "output", Data = new string('x', oversized ? PeerOutput.AtomicCharacters + 1 : 10) });
                await peer.RunAsync().WaitAsync(TimeSpan.FromSeconds(3));
                peer.Close();
                peer.Send(new LiveMessage { Op = "output", Data = "late" });
                Assert.Equal(1, detached);
                Assert.Equal(0, peer.PendingBytes);
                Assert.True(stream.Disposed);
            }
        }

        [Fact]
        public async Task UsualFullScrollbackScreenFitsAsOneAtomicReply()
        {
            using MemoryStream stream = new MemoryStream();
            PeerOutput peer = new PeerOutput(stream, () => { });
            string screen = string.Concat(Enumerable.Repeat(new string('a', 240) + "\n", 10000));
            peer.Send(new LiveMessage { Op = "screen", Data = screen, Revision = 42, Found = true });
            peer.Close();
            await peer.RunAsync().WaitAsync(TimeSpan.FromSeconds(3));
            LiveMessage received = LiveJson.Parse(Encoding.UTF8.GetString(stream.ToArray()))!;
            Assert.Equal(screen, received.Data);
            Assert.Equal(42UL, received.Revision);
            Assert.True(received.Found);
            Assert.Equal(0, peer.PendingBytes);
        }

        internal sealed class GateStream : Stream
        {
            private readonly bool ignoreCancellation;
            private readonly bool fail;
            private readonly TaskCompletionSource disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public bool Disposed { get; private set; }

            public GateStream(bool ignoreCancellation = false, bool fail = false)
            {
                this.ignoreCancellation = ignoreCancellation;
                this.fail = fail;
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                Entered.TrySetResult();
                try
                {
                    if (fail) throw new IOException("write failed");
                    await disposed.Task.WaitAsync(ignoreCancellation ? CancellationToken.None : cancellationToken);
                }
                finally
                {
                    Exited.TrySetResult();
                }
            }

            protected override void Dispose(bool disposing)
            {
                Disposed = true;
                disposed.TrySetResult();
                base.Dispose(disposing);
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private sealed class RecordingStream : Stream
        {
            public readonly SemaphoreSlim Written = new SemaphoreSlim(0);
            public int Count;
            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                LiveMessage message = LiveJson.Parse(Encoding.UTF8.GetString(buffer.Span))!;
                Assert.Equal(Count.ToString("D6") + new string('x', PeerOutput.ChunkCharacters - 6), message.Data);
                Count++;
                Written.Release();
                return ValueTask.CompletedTask;
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
