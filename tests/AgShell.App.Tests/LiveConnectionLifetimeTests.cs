using System.Collections;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Channels;
using AgShell.App;
using AgShell.Core;
using AgShell.Pty;
using Xunit.Abstractions;

namespace AgShell.App.Tests
{
    public class LiveConnectionLifetimeTests
    {
        private static readonly Assembly App = typeof(MainWindow).Assembly;
        private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);
        private readonly ITestOutputHelper output;

        public LiveConnectionLifetimeTests(ITestOutputHelper output)
        {
            this.output = output;
            ThreadPool.GetMinThreads(out int workers, out _);
            output.WriteLine("runtime={0}; processors={1}; workerMin={2}; threads={3}; queued={4}",
                System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, Environment.ProcessorCount,
                workers, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task DetachOrDisposeDuringOpenCannotInstallALateConnection(bool dispose)
        {
            using OwnedStream stream = new OwnedStream();
            using ManualResetEventSlim release = new ManualResetEventSlim();
            using CancellationTokenSource cancelConnect = new CancellationTokenSource();
            TaskCompletionSource entered = new TaskCompletionSource();
            TaskCompletionSource<object> adopted = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            int starts = 0;
            Func<string, int, Stream> connect = (_, _) =>
            {
                entered.TrySetResult();
                release.Wait(cancelConnect.Token);
                return stream;
            };
            object daemons = New("LiveDaemons", (Func<string, bool>)(_ => { Interlocked.Increment(ref starts); return false; }), connect);
            MethodInfo open = daemons.GetType().GetMethod("Open")!;
            Delegate adopt = Adapt(open.GetParameters()[2].ParameterType, pane => adopted.SetResult(pane));
            object? client = null;
            try
            {
                open.Invoke(daemons, new object[] { Guid.NewGuid().ToString(), new PtyStartOptions { CommandLine = "unused" }, adopt });
                object pane = await adopted.Task.WaitAsync(Deadline);
                client = Field(pane, "client")!;
                await entered.Task.WaitAsync(Deadline);
                Call(pane, dispose ? "Dispose" : "Detach");
                release.Set();
                await stream.ClosedTask.WaitAsync(Deadline);
                Task? writing = Field(client, "writing") as Task;
                output.WriteLine($"late-open dispose={dispose} closed={stream.Closed} readPending={stream.ReadPending} writingComplete={writing?.IsCompleted} starts={starts}");
                Assert.True(stream.Closed);
                Assert.False((bool)client.GetType().GetProperty("Alive")!.GetValue(client)!);
                Assert.Equal(0, starts);
                if (writing is not null)
                {
                    await writing.WaitAsync(Deadline);
                }
            }
            finally
            {
                release.Set();
                cancelConnect.Cancel();
                ((IDisposable?)client)?.Dispose();
            }
        }

        [Theory]
        [InlineData("eof")]
        [InlineData("read-error")]
        [InlineData("write-error")]
        [InlineData("dispose")]
        public async Task EndingEitherSideReleasesBlockedTransportAndOutgoing(string end)
        {
            using OwnedStream stream = new OwnedStream { BlockWrites = end != "write-error", FailWrites = end == "write-error" };
            object client = New("LiveClient", (Func<string, int, Stream>)((_, _) => stream));
            object pane = Call(client, "Attach", "pane", 80, 24, false, true)!;
            try
            {
                Assert.True((bool)Call(client, "Connect", "owned", TimeSpan.Zero)!);
                await stream.WriteEntered.Task.WaitAsync(Deadline);
                for (int i = 0; i < 32; i++)
                {
                    Call(pane, "Write", new string('x', 4096));
                }

                if (end == "dispose")
                {
                    ((IDisposable)client).Dispose();
                }
                else if (end == "read-error")
                {
                    stream.EndRead(new IOException("owned read failure"));
                }
                else if (end == "eof")
                {
                    stream.EndRead();
                }

                await Task.Delay(150);
                Task writing = (Task)Field(client, "writing")!;
                Channel<string> channel = (Channel<string>)Field(client, "outgoing")!;
                output.WriteLine($"end={end} closed={stream.Closed} readPending={stream.ReadPending} writerComplete={writing.IsCompleted} queueHasData={channel.Reader.TryPeek(out _)} disposed={stream.DisposeCount}");
                await writing.WaitAsync(Deadline);
                Assert.True(stream.Closed);
                Assert.False(channel.Reader.TryPeek(out _));
                Assert.False((bool)client.GetType().GetProperty("Alive")!.GetValue(client)!);
            }
            finally
            {
                ((IDisposable)client).Dispose();
            }
        }

        [Fact]
        public async Task ConnectedDetachDrainsInOrderWithoutEndingAnotherClient()
        {
            using OwnedStream stream = new OwnedStream();
            object client = New("LiveClient", (Func<string, int, Stream>)((_, _) => stream));
            client.GetType().GetProperty("ClosesWhenEmpty")!.SetValue(client, true);
            object first = Call(client, "Attach", "first", 80, 24, false, true)!;
            object second = Call(client, "Attach", "second", 80, 24, true, true)!;
            try
            {
                Assert.True((bool)Call(client, "Connect", "owned", TimeSpan.Zero)!);
                Call(first, "Detach");
                Assert.False(stream.Closed);
                Call(second, "Write", "hello");
                Call(second, "Detach");
                await ((Task)Field(client, "writing")!).WaitAsync(Deadline);
                await WaitUntil(() => stream.Closed);
                string[] lines = stream.Written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(6, lines.Length);
                Assert.Contains("flow", lines[0]);
                Assert.Contains("hello", lines[4]);
                Assert.Contains("detach", lines[5]);
                output.WriteLine($"normal-drain lines={lines.Length} disposed={stream.DisposeCount} readerPending={stream.ReadPending}");
            }
            finally
            {
                ((IDisposable)client).Dispose();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ClosingClientDuringConnectReleasesCandidateAndAllowsFreshClient(bool abandon)
        {
            for (int cycle = 0; cycle < 8; cycle++)
            {
                using OwnedStream stream = new OwnedStream();
                using ManualResetEventSlim release = new ManualResetEventSlim();
                using CancellationTokenSource cancelConnect = new CancellationTokenSource();
                TaskCompletionSource entered = new TaskCompletionSource();
                object client = New("LiveClient", (Func<string, int, Stream>)((_, _) =>
                {
                    entered.TrySetResult();
                    release.Wait(cancelConnect.Token);
                    return stream;
                }));
                Task<object?> connecting = Task.Run(() => Call(client, "Connect", "owned", TimeSpan.Zero));
                try
                {
                    await entered.Task.WaitAsync(Deadline);
                    if (abandon) { Call(client, "Abandon", -1); }
                    else { ((IDisposable)client).Dispose(); }
                    release.Set();
                    Assert.Equal(false, await connecting.WaitAsync(Deadline));
                    Assert.True(stream.Closed);
                    Assert.Equal(1, stream.DisposeCount);
                    Assert.Equal(false, Call(client, "Connect", "owned", TimeSpan.Zero));
                    using OwnedStream freshStream = new OwnedStream();
                    object fresh = New("LiveClient", (Func<string, int, Stream>)((_, _) => freshStream));
                    try { Assert.Equal(true, Call(fresh, "Connect", "owned", TimeSpan.Zero)); }
                    finally { ((IDisposable)fresh).Dispose(); }
                    Assert.True(freshStream.Closed);
                }
                finally
                {
                    release.Set();
                    cancelConnect.Cancel();
                    ((IDisposable)client).Dispose();
                    await connecting.WaitAsync(Deadline);
                }
            }
        }

        [Fact]
        public async Task BlockedDetachHasFiniteDrainAndReleasesBothLoops()
        {
            using OwnedStream stream = new OwnedStream { BlockWrites = true };
            object client = New("LiveClient", (Func<string, int, Stream>)((_, _) => stream));
            client.GetType().GetProperty("ClosesWhenEmpty")!.SetValue(client, true);
            object pane = Call(client, "Attach", "pane", 80, 24, false, true)!;
            try
            {
                Assert.Equal(true, Call(client, "Connect", "owned", TimeSpan.Zero));
                await stream.WriteEntered.Task.WaitAsync(Deadline);
                Stopwatch elapsed = Stopwatch.StartNew();
                Call(pane, "Detach");
                await ((Task)Field(client, "writing")!).WaitAsync(Deadline);
                await WaitUntil(() => !stream.ReadPending);
                Assert.True(stream.Closed);
                Assert.Equal(1, stream.DisposeCount);
                Assert.False(((Channel<string>)Field(client, "outgoing")!).Reader.TryPeek(out _));
                output.WriteLine($"blocked-detach closed={stream.Closed} writerComplete=True readerPending={stream.ReadPending} elapsedMs={elapsed.Elapsed.TotalMilliseconds:F3}");
            }
            finally { ((IDisposable)client).Dispose(); }
        }

        [Fact]
        public async Task FlushStillAllowsConfirmedReplyBeforeConnectionEnds()
        {
            using OwnedStream stream = new OwnedStream();
            object client = New("LiveClient", (Func<string, int, Stream>)((_, _) => stream));
            try
            {
                Assert.Equal(true, Call(client, "Connect", "owned", TimeSpan.Zero));
                await WaitUntil(() => stream.ReadPending);
                Task<string?> stopping = (Task<string?>)Call(client, "StopConfirmedAsync", "pane")!;
                await ((Task)Field(client, "writing")!).WaitAsync(Deadline);
                Assert.False(stream.Closed);
                stream.ReplyAndEnd("{\"op\":\"killed\",\"id\":\"pane\",\"request\":1}\n");
                Assert.Null(await stopping.WaitAsync(Deadline));
                await WaitUntil(() => stream.Closed);
            }
            finally { ((IDisposable)client).Dispose(); }
        }

        [Fact]
        public async Task RealOwnedPipeDisconnectCompletesIdleWriter()
        {
            string name = "agshell-fixture-" + Guid.NewGuid().ToString("N");
            using NamedPipeServerStream server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            object client = New("LiveClient");
            try
            {
                Task accepted = server.WaitForConnectionAsync();
                Assert.Equal(true, await Task.Run(() => Call(client, "Connect", name, TimeSpan.Zero)).WaitAsync(Deadline));
                await accepted.WaitAsync(Deadline);
                Task writer = (Task)Field(client, "writing")!;
                server.Dispose();
                await writer.WaitAsync(Deadline);
                Assert.False((bool)client.GetType().GetProperty("Alive")!.GetValue(client)!);
                Assert.False(((Channel<string>)Field(client, "outgoing")!).Reader.TryPeek(out _));
            }
            finally { ((IDisposable)client).Dispose(); }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3500)]
        public async Task LateRealPipeFromProductionOpenIsClosedWithoutSendingOpen(int deliveryDelayMilliseconds)
        {
            string name = "agshell-fixture-" + Guid.NewGuid().ToString("N");
            using NamedPipeServerStream server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            using ManualResetEventSlim release = new ManualResetEventSlim();
            using CancellationTokenSource cancelConnect = new CancellationTokenSource();
            TaskCompletionSource<NamedPipeClientStream> reached = new TaskCompletionSource<NamedPipeClientStream>();
            object? client = null;
            Func<string, int, Stream> connect = (_, timeout) =>
            {
                NamedPipeClientStream candidate = (NamedPipeClientStream)App.GetType("AgShell.App.LiveClient")!.GetMethod("ConnectPipe", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { name, timeout })!;
                try
                {
                    reached.SetResult(candidate);
                    release.Wait(cancelConnect.Token);
                    return candidate;
                }
                catch
                {
                    candidate.Dispose();
                    throw;
                }
            };
            object daemons = New("LiveDaemons", (Func<string, bool>)(_ => throw new InvalidOperationException("Unexpected daemon start")), connect);
            MethodInfo open = daemons.GetType().GetMethod("Open")!;
            TaskCompletionSource<object> adopted = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            Delegate adopt = Adapt(open.GetParameters()[2].ParameterType, pane => adopted.SetResult(pane));
            try
            {
                Task accepted = server.WaitForConnectionAsync();
                open.Invoke(daemons, new object[] { Guid.NewGuid().ToString(), new PtyStartOptions { CommandLine = "unused" }, adopt });
                object pane = await adopted.Task.WaitAsync(Deadline);
                client = Field(pane, "client")!;
                NamedPipeClientStream candidate = await reached.Task.WaitAsync(Deadline);
                await accepted.WaitAsync(Deadline);
                await Task.Delay(deliveryDelayMilliseconds);
                Microsoft.Win32.SafeHandles.SafePipeHandle handle = candidate.SafePipeHandle;
                Assert.False(handle.IsClosed);
                Call(pane, "Detach");
                release.Set();
                Assert.Equal(0, await server.ReadAsync(new byte[1]).AsTask().WaitAsync(Deadline));
                await WaitUntil(() => handle.IsClosed);
                Assert.False((bool)client.GetType().GetProperty("Alive")!.GetValue(client)!);
                Assert.False(((Channel<string>)Field(client, "outgoing")!).Reader.TryPeek(out _));
            }
            finally
            {
                release.Set();
                cancelConnect.Cancel();
                if (client is IDisposable owned) { owned.Dispose(); }
            }
        }

        private static async Task WaitUntil(Func<bool> condition)
        {
            using CancellationTokenSource deadline = new CancellationTokenSource(Deadline);
            while (!condition())
            {
                await Task.Delay(10, deadline.Token);
            }
        }

        private static object New(string name, params object[] args) => Activator.CreateInstance(App.GetType("AgShell.App." + name)!, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
        private static object? Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);
        private static object? Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(target, args);

        private static Delegate Adapt(Type type, Action<object> action)
        {
            ParameterExpression pane = Expression.Parameter(type.GenericTypeArguments[0]);
            return Expression.Lambda(type, Expression.Invoke(Expression.Constant(action), Expression.Convert(pane, typeof(object))), pane).Compile();
        }

        private static Delegate AdaptPair(Type type, Action<object, string> action)
        {
            ParameterExpression key = Expression.Parameter(type.GenericTypeArguments[0]);
            ParameterExpression text = Expression.Parameter(typeof(string));
            return Expression.Lambda(type, Expression.Invoke(Expression.Constant(action), Expression.Convert(key, typeof(object)), text), key, text).Compile();
        }

        private sealed class OwnedStream : Stream
        {
            private readonly TaskCompletionSource<int> readEnd = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource writeEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly TaskCompletionSource closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            private int offset;
            private byte[]? reply;
            private int disposed;
            public byte[] Input { get; set; } = Encoding.UTF8.GetBytes("{\"op\":\"flow\",\"flowVersion\":1,\"ioVersion\":1,\"request\":-1}\n");
            public bool BlockWrites { get; init; }
            public bool FailWrites { get; init; }
            public bool Closed => Volatile.Read(ref disposed) != 0;
            public Task ClosedTask => closed.Task;
            public int DisposeCount { get; private set; }
            public bool ReadPending { get; private set; }
            public StringBuilder Written { get; } = new StringBuilder();
            public TaskCompletionSource WriteEntered { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public override bool CanRead => !Closed;
            public override bool CanWrite => !Closed;
            public override bool CanSeek => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                ObjectDisposedException.ThrowIf(Closed, this);
                int count = Math.Min(buffer.Length, Input.Length - offset);
                if (count > 0)
                {
                    Input.AsMemory(offset, count).CopyTo(buffer);
                    offset += count;
                    return count;
                }

                ReadPending = true;
                try
                {
                    int result = await readEnd.Task.WaitAsync(cancellationToken);
                    byte[]? data = Interlocked.Exchange(ref reply, null);
                    if (data is not null)
                    {
                        data.CopyTo(buffer);
                        return data.Length;
                    }

                    return result;
                }
                finally { ReadPending = false; }
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                ObjectDisposedException.ThrowIf(Closed, this);
                WriteEntered.TrySetResult();
                if (FailWrites) { throw new IOException("owned write failure"); }
                if (BlockWrites) { await writeEnd.Task.WaitAsync(cancellationToken); }
                ObjectDisposedException.ThrowIf(Closed, this);
                Written.Append(Encoding.UTF8.GetString(buffer.Span));
            }

            public void ReplyAndEnd(string line)
            {
                reply = Encoding.UTF8.GetBytes(line);
                readEnd.TrySetResult(0);
            }

            public void EndRead(Exception? error = null)
            {
                if (error is null) { readEnd.TrySetResult(0); }
                else { readEnd.TrySetException(error); }
            }

            protected override void Dispose(bool disposing)
            {
                if (Interlocked.Exchange(ref disposed, 1) == 0)
                {
                    DisposeCount++;
                    readEnd.TrySetException(new ObjectDisposedException(nameof(OwnedStream)));
                    writeEnd.TrySetException(new ObjectDisposedException(nameof(OwnedStream)));
                    closed.TrySetResult();
                }

                base.Dispose(disposing);
            }
        }
    }
}
