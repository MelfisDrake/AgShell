using System.Collections;
using System.IO;
using System.IO.Pipes;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AgShell.App;
using AgShell.Core;
using AgShell.Protocol;
using Xunit.Abstractions;

namespace AgShell.App.Tests
{
    public sealed class OutputFlowTests(ITestOutputHelper output)
    {
        private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
        private static readonly Assembly App = typeof(MainWindow).Assembly;
        private static readonly Assembly Live = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "agshell-live.dll"));

        [Fact]
        public async Task ConnectedAttachAdoptsBeforeImmediateOutputAndDrainsEveryCredit()
        {
            await using Fixture fixture = await Fixture.StartAsync(connectedOnly: true);
            fixture.InitialOutput = "\u001b[32mпервый😀\u001b[0m\r\n";
            using ManualResetEventSlim release = new ManualResetEventSlim();
            TaskCompletionSource adopting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            MethodInfo attach = fixture.Client.GetType().GetMethod("AttachAdopted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Type callbackType = attach.GetParameters()[5].ParameterType;
            ParameterExpression parameter = Expression.Parameter(callbackType.GenericTypeArguments[0]);
            Action<object> adopt = pane =>
            {
                adopting.TrySetResult();
                Assert.True(release.Wait(Deadline));
                Call(fixture.Host, "StartRemote", fixture.Key, pane);
            };
            Delegate callback = Expression.Lambda(callbackType, Expression.Invoke(Expression.Constant(adopt), Expression.Convert(parameter, typeof(object))), parameter).Compile();
            Task attaching = Task.Run(() => attach.Invoke(fixture.Client, new object[] { "pane", 80, 24, false, true, callback }));
            try
            {
                await adopting.Task.WaitAsync(Deadline);
                Assert.NotNull(await ((Task<List<LivePaneInfo>?>)Call(fixture.Client, "ListAsync")!).WaitAsync(Deadline));
                lock (fixture.Requests) Assert.DoesNotContain("attach", fixture.Requests);
                release.Set();
                await attaching.WaitAsync(Deadline);
                await Until(() => fixture.HostFlow.PendingFrames > 0);
                string chunk = "следующий😀\r\n" + new string('x', 4096);
                const int count = 32;
                Task producer = fixture.ProduceAsync(chunk, count);
                string expected = fixture.InitialOutput + string.Concat(Enumerable.Repeat(chunk, count));
                StringBuilder received = new StringBuilder();
                int frames = 0;
                while (received.Length < expected.Length)
                {
                    await Until(() => fixture.PendingPackets > 0);
                    foreach (object packet in fixture.Flush())
                    {
                        received.Append(Property<string>(packet, "Data"));
                        Assert.Equal(OutputAcknowledgement.Accepted, fixture.Ack(packet));
                        frames++;
                    }
                }
                await producer.WaitAsync(Deadline);
                await Until(() => fixture.DaemonFlow.PendingFrames == 0 && fixture.PeerPendingBytes == 0);
                Assert.Equal(expected, received.ToString());
                Assert.Equal(count + 1, frames);
                Assert.Equal(0, fixture.ReceiverFlow.PendingBytes);
                Assert.Equal(0, fixture.HostFlow.PendingBytes);
                Assert.True(Property<bool>(fixture.Client, "Alive"));
                output.WriteLine("connectedAttach=true; adoptionBeforeRequest=true; immediateFirstOutput=true; frames={0}; exactUnicodeAnsi=true; daemonFinal=0; receiverFinal=0; hostFinal=0; peerFinal=0", frames);
            }
            finally
            {
                release.Set();
                await attaching.WaitAsync(Deadline);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ProductionOutputRemainsBoundedUntilConsumptionThenDrainsAcrossSwap(bool snapshot)
        {
            await using Fixture fixture = await Fixture.StartAsync();
            string chunk = "\u001b[32mПривет😀\u001b[0m\r\n" + new string('x', 4096);
            const int count = 256;
            string burst = string.Concat(Enumerable.Repeat(chunk, count));
            TaskCompletionSource stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.DaemonFlow.Stalled += () => stalled.TrySetResult();
            if (snapshot) Call(fixture.Flow, "Replay", burst);
            Task producer = fixture.ProduceAsync(chunk, count);
            await Until(() => fixture.HostFlow.PendingFrames == OutputFlow.MaximumFrames && fixture.PendingPackets == OutputFlow.MaximumFrames);
            Assert.False(producer.IsCompleted);
            Assert.InRange(fixture.DaemonFlow.PendingFrames, 1, OutputFlow.MaximumFrames);
            long stalledHostBytes = fixture.HostFlow.PendingBytes;
            if (!snapshot) Assert.Equal(16 * 2L * chunk.Length, stalledHostBytes);

            List<object> posted = fixture.Flush();
            Assert.Equal(16, posted.Count);
            Assert.Equal(16, fixture.HostFlow.PendingFrames);
            Assert.Equal(16, fixture.InFlightPackets);
            Assert.False(producer.IsCompleted);
            if (!snapshot)
            {
                await stalled.Task.WaitAsync(TimeSpan.FromSeconds(15));
                Assert.True(Property<bool>(fixture.Client, "Alive"));
                Assert.Equal(16, fixture.HostFlow.PendingFrames);
            }
            Assert.NotNull(await ((Task<List<LivePaneInfo>?>)Call(fixture.Client, "ListAsync")!).WaitAsync(Deadline));
            Assert.Null(await ((Task<DaemonScreen?>)Call(fixture.Client, "ScreenAsync", "pane", true)!).WaitAsync(Deadline));

            object destination = NewKey(PaneRole.Split);
            Call(fixture.Host, "Swap", fixture.Key, destination);
            fixture.Key = destination;
            object first = posted[0];
            fixture.SendAck(Property<string>(fixture.Flow, "Id"), "1", "other-pane");
            Assert.Equal(16, fixture.DaemonFlow.PendingFrames);
            Assert.Equal(OutputAcknowledgement.Invalid, fixture.Ack(posted[1]));
            Assert.Equal(16, fixture.HostFlow.PendingFrames);
            StringBuilder received = new StringBuilder();
            int frames = 0;
            string expected = snapshot ? burst + burst : burst;
            while (received.Length < expected.Length)
            {
                if (posted.Count == 0)
                {
                    await Until(() => fixture.PendingPackets > 0);
                    posted.AddRange(fixture.Flush());
                }
                object packet = posted[0];
                posted.RemoveAt(0);
                received.Append(Property<string>(packet, "Data"));
                Assert.Equal(OutputAcknowledgement.Accepted, fixture.Ack(packet));
                frames++;
                if (frames == 1)
                {
                    Assert.Equal(OutputAcknowledgement.Ignored, fixture.Ack(first));
                    Assert.Equal(OutputAcknowledgement.Ignored, Call(fixture.Host, "Acknowledge", Guid.NewGuid().ToString("N"), "1"));
                }
            }
            await producer.WaitAsync(Deadline);
            await Until(() => fixture.DaemonFlow.PendingFrames == 0 && fixture.PeerPendingBytes == 0);
            Assert.Equal(expected, received.ToString());
            Assert.Equal(0, fixture.HostFlow.PendingBytes);
            Assert.Equal(0, fixture.ReceiverFlow.PendingBytes);
            Assert.Equal(0, fixture.InFlightPackets);
            Assert.Equal(0, fixture.PendingPackets);
            Assert.Equal("pane", Call(fixture.Host, "DaemonPaneId", fixture.Key));
            Assert.True(Property<bool>(fixture.Client, "Alive"));
            Assert.InRange(fixture.HostFlow.PeakBytes, 1, OutputFlow.PayloadByteBudget);
            Assert.InRange(fixture.DaemonFlow.PeakBytes, 1, OutputFlow.PayloadByteBudget);
            Assert.InRange(fixture.PeerPeakBytes, 1, PeerOutputBound());
            output.WriteLine("snapshot={0}; chunks={1}; UTF16chars={2}; frames={3}; stallHostPayloadBytes={4}; hostPeakPayloadBytes={5}; daemonPeakPayloadBytes={6}; peerPeakRetainedBytes={7}; clientPeakPayloadBytes={8}; postedFramesAtStall=16; hostFinal=0; clientFinal=0; daemonFinal=0; peerFinal=0; decodedUTF8bytes={9}; sha256={10}",
                snapshot, count, expected.Length, frames, stalledHostBytes, fixture.HostFlow.PeakBytes, fixture.DaemonFlow.PeakBytes, fixture.PeerPeakBytes, fixture.ReceiverFlow.PeakBytes, Encoding.UTF8.GetByteCount(received.ToString()), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(received.ToString()))));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ClosingOrStoppingPausedOutputDoesNotBlockTheControlReader(bool stop)
        {
            await using Fixture fixture = await Fixture.StartAsync();
            Task producer = fixture.ProduceAsync(new string('x', 16384), 64);
            await Until(() => fixture.HostFlow.PendingFrames == 16);
            if (stop)
                Assert.Null(await ((Task<string?>)Call(fixture.Client, "StopConfirmedAsync", "pane")!).WaitAsync(Deadline));
            else
                ((IDisposable)fixture.Client).Dispose();
            await Until(() => fixture.DaemonFlow.PendingFrames == 0);
            await producer.WaitAsync(Deadline);
            Assert.Equal(0, fixture.DaemonFlow.PendingBytes);
            Assert.False(Property<bool>(fixture.Client, "PaneEnded"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task OldDaemonIsRejectedBeforeAttachWithoutStartingOrStoppingAnything(bool flowOnly)
        {
            await using Fixture fixture = await Fixture.StartAsync(legacy: true, flowOnly: flowOnly);
            await Until(() => !Property<bool>(fixture.Client, "Alive"));
            Assert.Contains("output-flow-v1-required", Property<string>(fixture.Client, "LastError"));
            Assert.DoesNotContain(fixture.Requests, op => op is "open" or "attach" or "stop" or "shutdown");
            Assert.Contains("flow", fixture.Requests);
        }

        [Fact]
        public async Task PublishedFinalFrameHasFiniteStallDiagnosisAndCloseCancelsItsWaiters()
        {
            OutputFlow flow = new OutputFlow();
            TaskCompletionSource stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            flow.Stalled += () => stalled.TrySetResult();
            for (int i = 0; i < 16; i++)
            {
                Assert.True(flow.TryReserve(16384, out string? sequence));
                flow.Publish(sequence!);
            }
            Task<string?> waiting = flow.ReserveAsync(1);
            Assert.False(waiting.IsCompleted);
            await stalled.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(16, flow.PendingFrames);
            flow.Close();
            Assert.Null(await waiting.WaitAsync(Deadline));
            Assert.Equal(0, flow.PendingBytes);
        }

        [Fact]
        public async Task SlowViewerBackpressuresThePaneWhileLegacyFailureDoesNotEndHealthyViewers()
        {
            await using Fixture fixture = await Fixture.StartAsync();
            using RecordingOutput healthy = new RecordingOutput();
            using BlockedOutput slow = new BlockedOutput();
            fixture.AddViewer(healthy);
            fixture.AddViewer(slow, 16 * 1024);
            string chunk = "\u001b[32mПривет😀\u001b[0m\r\n" + new string('x', 4096);
            Task producer = fixture.ProduceAsync(chunk, 256);
            await Until(() => fixture.PendingPackets == 16 && slow.Closed && fixture.ViewerCount == 2);
            Assert.False(producer.IsCompleted);
            Assert.InRange(healthy.Frames, 1, 16);
            Assert.Equal(2, fixture.ViewerCount);
            Assert.True(Property<bool>(fixture.Client, "Alive"));
            Assert.False(((CancellationTokenSource)Field(fixture.Daemon, "stop")!).IsCancellationRequested);
            int consumed = 0;
            while (consumed < 256)
            {
                await Until(() => fixture.PendingPackets > 0);
                foreach (object packet in fixture.Flush())
                {
                    Assert.Equal(OutputAcknowledgement.Accepted, fixture.Ack(packet));
                    consumed++;
                }
            }
            await producer.WaitAsync(Deadline);
            await Until(() => healthy.Frames == 256);
            Assert.Equal(string.Concat(Enumerable.Repeat(chunk, 256)), healthy.Text);
            Assert.False(Property<bool>(fixture.Client, "PaneEnded"));
            output.WriteLine("viewers: flow-stalled producer blocked; failed legacy peer detached; healthy frames=256 exact; daemon stop=false; no real shell started");
        }

        [Fact]
        public async Task ResetAndStaleAcknowledgementsCannotReleaseTheNewGeneration()
        {
            await using Fixture fixture = await Fixture.StartAsync();
            Task producer = fixture.ProduceAsync(new string('x', 16384), 64);
            await Until(() => fixture.PendingPackets == 16);
            OutputFlow oldHost = fixture.HostFlow;
            OutputFlow oldDaemon = fixture.DaemonFlow;
            object stale = fixture.Flush()[0];
            string oldId = Property<string>(fixture.Flow, "Id");
            fixture.ResetGeneration();
            await Until(() => !ReferenceEquals(oldHost, fixture.HostFlow) && fixture.PendingPackets == 16);
            Assert.Equal(0, oldHost.PendingBytes);
            Assert.Equal(0, oldDaemon.PendingBytes);
            fixture.SendAck(oldId, "1");
            Assert.Equal(OutputAcknowledgement.Ignored, fixture.Ack(stale));
            Assert.Equal(16, fixture.HostFlow.PendingFrames);
            Assert.Equal(16, fixture.DaemonFlow.PendingFrames);
            ((IDisposable)fixture.Client).Dispose();
            await producer.WaitAsync(Deadline);
            Assert.Equal(0, fixture.DaemonFlow.PendingBytes);
        }

        private sealed class RecordingOutput : Stream
        {
            private readonly object sync = new object();
            private readonly StringBuilder text = new StringBuilder();
            private int frames;
            public int Frames { get { lock (sync) { return frames; } } }
            public string Text { get { lock (sync) { return text.ToString(); } } }
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            {
                LiveMessage message = LiveJson.Parse(Encoding.UTF8.GetString(buffer.Span).TrimEnd('\n'))!;
                Assert.Null(message.FlowId);
                lock (sync) { text.Append(message.Data); frames++; }
                return ValueTask.CompletedTask;
            }
        }

        private sealed class BlockedOutput : Stream
        {
            private readonly TaskCompletionSource closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public bool Closed => closed.Task.IsCompleted;
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => await closed.Task.WaitAsync(cancellationToken);
            protected override void Dispose(bool disposing) { closed.TrySetResult(); base.Dispose(disposing); }
        }

        [Fact]
        public void CreditsRequirePublishedOrderedFramesAndNeverLeaveASmallUnacknowledgedTail()
        {
            OutputFlow flow = new OutputFlow();
            OutputFlow other = new OutputFlow();
            Assert.True(flow.TryReserve(5000, out string? first));
            Assert.True(flow.TryReserve(1, out string? last));
            Assert.Equal(OutputAcknowledgement.Invalid, flow.Acknowledge(first!));
            flow.Publish(first!);
            flow.Publish(last!);
            Assert.Equal(OutputAcknowledgement.Invalid, flow.Acknowledge(last!));
            Assert.Equal(OutputAcknowledgement.Invalid, flow.Acknowledge("01"));
            Assert.Equal(10002, flow.PendingBytes);
            Assert.Equal(OutputAcknowledgement.Accepted, flow.Acknowledge(first!));
            Assert.Equal(OutputAcknowledgement.Ignored, flow.Acknowledge(first!));
            Assert.Equal(2, flow.PendingBytes);
            Assert.Equal(OutputAcknowledgement.Accepted, flow.Acknowledge(last!));
            Assert.Equal(0, flow.PendingBytes);
            Assert.True(flow.Drained.IsCompleted);
            Assert.True(other.TryReserve(1, out _));
            flow.Close();
            Assert.Equal(2, other.PendingBytes);
            other.Close();
        }

        [Fact]
        public async Task SessionHostAdmissionCanBeCanceledWithoutBlockingAnotherPane()
        {
            object client = NewApp("LiveClient");
            object first = Call(client, "Attach", "first", 80, 24, false, true)!;
            object second = Call(client, "Attach", "second", 80, 24, false, true)!;
            object host = NewApp("SessionHost");
            object key = NewKey(PaneRole.Main), other = NewKey(PaneRole.Split);
            Call(host, "StartRemote", key, first);
            Call(host, "StartRemote", other, second);
            Task producing = Task.Run(() =>
            {
                for (int i = 0; i < 64; i++) Call(first, "RaiseOutput", new string('x', 16384));
            });
            try
            {
                object running = ((IDictionary)Field(host, "shells")!)[key]!;
                OutputFlow flow = Property<OutputFlow>(running, "Flow");
                await Until(() => flow.PendingFrames == 16);
                Assert.False(producing.IsCompleted);
                Assert.Equal(524288, flow.PendingBytes);
                Call(host, "Detach", key);
                await producing.WaitAsync(Deadline);
                Assert.Equal(0, flow.PendingBytes);
                Assert.Equal(true, Call(host, "IsRunning", other));
                Assert.False(Property<bool>(client, "Closed"));
                Call(second, "RaiseOutput", "healthy😀");
                MethodInfo flush = host.GetType().GetMethod("Flush")!;
                List<object> packets = new List<object>();
                flush.Invoke(host, new object[] { Adapt(flush.GetParameters()[0].ParameterType, (destination, packet) => { Assert.Equal(other, destination); packets.Add(packet); }) });
                Assert.Equal("healthy😀", Property<string>(Assert.Single(packets), "Data"));
            }
            finally
            {
                ((IDisposable)host).Dispose();
                ((IDisposable)client).Dispose();
                await producing.WaitAsync(Deadline);
            }
        }

        [Fact]
        public async Task InjectionAdmissionRemainsFiniteWithoutPreventingConsumptionAcknowledgements()
        {
            await using Fixture fixture = await Fixture.StartAsync();
            string chunk = new string('x', 16384);
            const string marker = "accepted-injection😀";
            Task producer = fixture.ProduceAsync(chunk, 64);
            await Until(() => fixture.PendingPackets == 16);
            Call(fixture.Client, "Send", new LiveMessage { Op = "inject", Id = "pane", Data = marker });
            await Until(() => fixture.Injecting == 1);
            Call(fixture.Client, "Send", new LiveMessage { Op = "inject", Id = "pane", Data = "rejected-injection" });
            await Until(() => Property<string?>(fixture.Client, "LastError") == "output-injection-busy");
            Assert.False(producer.IsCompleted);
            StringBuilder data = new StringBuilder();
            while (data.Length < chunk.Length * 64 + marker.Length)
            {
                await Until(() => fixture.PendingPackets > 0);
                foreach (object packet in fixture.Flush())
                {
                    data.Append(Property<string>(packet, "Data"));
                    Assert.Equal(OutputAcknowledgement.Accepted, fixture.Ack(packet));
                }
            }
            await producer.WaitAsync(Deadline);
            await Until(() => fixture.Injecting == 0 && fixture.DaemonFlow.PendingFrames == 0);
            Assert.Equal(string.Concat(Enumerable.Repeat(chunk, 64)), data.ToString().Replace(marker, string.Empty, StringComparison.Ordinal));
            Assert.DoesNotContain("rejected-injection", data.ToString());
            Assert.True(Property<bool>(fixture.Client, "Alive"));
        }

        [Fact]
        public async Task BlockedNativeInputDoesNotBlockOutputAcknowledgementsOrStop()
        {
            await using Fixture fixture = await Fixture.StartAsync();
            using ManualResetEventSlim release = new ManualResetEventSlim();
            TaskCompletionSource entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using AgShell.Pty.PseudoConsoleSession shell = new AgShell.Pty.PseudoConsoleSession(new AgShell.Pty.PtyStartOptions { CommandLine = "unused" });
            using AgShell.Pty.PaneIoQueue io = new AgShell.Pty.PaneIoQueue(_ => { entered.TrySetResult(); Assert.True(release.Wait(Deadline)); }, (_, _, _) => { });
            typeof(AgShell.Pty.PseudoConsoleSession).GetField("io", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(shell, io);
            fixture.Daemon.GetType().GetField("pty", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(fixture.Daemon, shell);
            object pane = ((IDictionary)Field(fixture.Client, "panes")!)["pane"]!;
            TaskCompletionSource rejected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            pane.GetType().GetEvent("InputRejected")!.AddEventHandler(pane, (Action<string>)(reason => { if (reason == "native-input-queue-full") rejected.TrySetResult(); }));
            fixture.SetLeader();
            try
            {
                Call(pane, "Write", "blocked");
                await entered.Task.WaitAsync(Deadline);
                for (int i = 0; i < 40; i++) Call(pane, "Write", new string('x', 16384));
                await rejected.Task.WaitAsync(Deadline);
                Assert.InRange(io.PendingBytes, 1, AgShell.Pty.PaneIoQueue.ByteBudget);
                Assert.True(Property<bool>(fixture.Client, "Alive"));
                await fixture.OverflowLegacyAsync(shell);
                Assert.True(Property<bool>(fixture.Client, "Alive"));
                Task producer = fixture.ProduceAsync(new string('y', 16384), 64);
                await Until(() => fixture.HostFlow.PendingFrames == 16);
                int received = 0;
                while (received < 64)
                {
                    await Until(() => fixture.PendingPackets > 0);
                    foreach (object packet in fixture.Flush()) { fixture.Ack(packet); received++; }
                }
                await producer.WaitAsync(Deadline);
                Assert.Single((await ((Task<List<LivePaneInfo>?>)Call(fixture.Client, "ListAsync")!).WaitAsync(Deadline))!);
                Assert.Null(await ((Task<DaemonScreen?>)Call(fixture.Client, "ScreenAsync", "pane", true)!).WaitAsync(Deadline));
                Assert.Null(await ((Task<string?>)Call(fixture.Client, "StopConfirmedAsync", "pane")!).WaitAsync(Deadline));
                Assert.True(io.PendingBytes > 0);
                output.WriteLine("blockedNativeInput=true; modernOverflowRejected=true; controlReaderResponsive=true; ACKedOutputUTF16chars=1048576; nativeQueuePeakBytes={0}; inputReleasedAfterStop=true", io.PeakBytes);
            }
            finally
            {
                io.Dispose();
                release.Set();
                await Until(() => io.PendingBytes == 0);
            }
        }

        [Fact]
        public async Task TypedReplyWaitsForPhysicalWriteWhileControlReaderRemainsAvailable()
        {
            await using Fixture fixture = await Fixture.StartAsync();
            using ManualResetEventSlim release = new ManualResetEventSlim();
            TaskCompletionSource entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using AgShell.Pty.PseudoConsoleSession shell = new AgShell.Pty.PseudoConsoleSession(new AgShell.Pty.PtyStartOptions { CommandLine = "unused" });
            using AgShell.Pty.PaneIoQueue io = new AgShell.Pty.PaneIoQueue(_ => { entered.TrySetResult(); Assert.True(release.Wait(Deadline)); }, (_, _, _) => { });
            typeof(AgShell.Pty.PseudoConsoleSession).GetField("io", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(shell, io);
            fixture.EncodedTypeShell = shell;
            try
            {
                Task<bool> typed = (Task<bool>)Call(fixture.Client, "TypeAsync", "pane", "typed😀")!;
                await entered.Task.WaitAsync(Deadline);
                Assert.False(typed.IsCompleted);
                Assert.NotNull(await ((Task<List<LivePaneInfo>?>)Call(fixture.Client, "ListAsync")!).WaitAsync(Deadline));
                release.Set();
                Assert.True(await typed.WaitAsync(Deadline));
                await Until(() => io.PendingBytes == 0);
            }
            finally { release.Set(); }
        }

        private static long PeerOutputBound() => 64L * 1024 * 1024;
        private static object NewKey(PaneRole pane) => Activator.CreateInstance(App.GetType("AgShell.App.PaneKey")!, Guid.NewGuid(), pane)!;
        private static object NewApp(string name, params object[] args) => Activator.CreateInstance(App.GetType("AgShell.App." + name)!, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
        private static object? Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);
        private static T Property<T>(object target, string name) => (T)target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(target)!;
        private static object? Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(target, args);
        private static async Task Until(Func<bool> ready)
        {
            using CancellationTokenSource timeout = new CancellationTokenSource(Deadline);
            while (!ready()) await Task.Delay(5, timeout.Token);
        }
        private static Delegate Adapt(Type type, Action<object, object> action)
        {
            ParameterExpression first = Expression.Parameter(type.GenericTypeArguments[0]);
            ParameterExpression second = Expression.Parameter(type.GenericTypeArguments[1]);
            return Expression.Lambda(type, Expression.Invoke(Expression.Constant(action), Expression.Convert(first, typeof(object)), Expression.Convert(second, typeof(object))), first, second).Compile();
        }

        private sealed class Fixture : IAsyncDisposable
        {
            private readonly string pipeName = "agshell-flow-test-" + Guid.NewGuid().ToString("N");
            private readonly NamedPipeServerStream pipe;
            private Task reading = Task.CompletedTask;
            private Task writing = Task.CompletedTask;
            private readonly List<Task> producers = new List<Task>();
            private object? peer;
            private readonly List<(object Peer, Task Writing, Stream Stream)> companions = new List<(object, Task, Stream)>();
            private readonly bool legacy;
            private readonly bool flowOnly;
            private readonly TaskCompletionSource admitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public AgShell.Pty.PseudoConsoleSession? EncodedTypeShell { get; set; }
            public object Client { get; }
            public object Host { get; } = NewApp("SessionHost");
            public object Key { get; set; } = NewKey(PaneRole.Main);
            public object Daemon { get; }
            public object Flow => Property<object>(peer!, "Flow");
            public OutputFlow DaemonFlow => Property<OutputFlow>(Flow, "Window");
            private object Running => ((IDictionary)Field(Host, "shells")!).Values.Cast<object>().Single();
            public OutputFlow HostFlow => Property<OutputFlow>(Running, "Flow");
            public OutputFlow ReceiverFlow => (OutputFlow)Field(((IDictionary)Field(Client, "panes")!)["pane"]!, "receiving")!;
            public int InFlightPackets => ((IDictionary)Field(Running, "inFlight")!).Count;
            public int PendingPackets => ((ICollection)Field(Running, "pending")!).Count;
            public long PeerPendingBytes => Property<long>(Property<object>(peer!, "Output"), "PendingBytes");
            public long PeerPeakBytes => Property<long>(Property<object>(peer!, "Output"), "PeakBytes");
            public List<string> Requests { get; } = new List<string>();
            public string? InitialOutput { get; set; }

            private Fixture(bool legacy, bool flowOnly, bool connectedOnly)
            {
                this.legacy = legacy;
                this.flowOnly = flowOnly;
                pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                Client = NewApp("LiveClient", (Func<string, int, Stream>)((_, _) =>
                {
                    NamedPipeClientStream stream = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                    stream.Connect(1000);
                    return stream;
                }));
                Daemon = Activator.CreateInstance(Live.GetType("AgShell.Live.PaneDaemon")!, new object?[] { pipeName, TimeSpan.FromSeconds(30), null })!;
                if (!connectedOnly)
                {
                    object pane = Call(Client, "Attach", "pane", 80, 24, false, true)!;
                    Call(Host, "StartRemote", Key, pane);
                }
            }

            public static async Task<Fixture> StartAsync(bool legacy = false, bool flowOnly = false, bool connectedOnly = false)
            {
                Fixture fixture = new Fixture(legacy, flowOnly, connectedOnly);
                try
                {
                    Task accepted = fixture.pipe.WaitForConnectionAsync();
                    Assert.True((bool)Call(fixture.Client, "Connect", "owned", TimeSpan.Zero)!);
                    await accepted.WaitAsync(Deadline);
                    fixture.StartPeer();
                    fixture.reading = fixture.ReadAsync();
                    if (!legacy && !connectedOnly)
                    {
                        await fixture.admitted.Task.WaitAsync(Deadline);
                        await Until(() => Equals(Call(fixture.Host, "ProcessId", fixture.Key), 123));
                    }
                    return fixture;
                }
                catch { await fixture.DisposeAsync(); throw; }
            }

            private void StartPeer()
            {
                Type peerType = Live.GetType("AgShell.Live.PaneDaemon+Client")!;
                Type callbackType = peerType.GetConstructors()[0].GetParameters()[2].ParameterType;
                Delegate disconnected = Delegate.CreateDelegate(callbackType, Daemon, Daemon.GetType().GetMethod("Disconnect", BindingFlags.Instance | BindingFlags.NonPublic)!);
                peer = Activator.CreateInstance(peerType, new object[] { pipe, 1, disconnected, PeerOutputBound() })!;
                ((IList)Field(Daemon, "clients")!).Add(peer);
                writing = (Task)Call(peer, "WriteLoopAsync")!;
            }

            private async Task ReadAsync()
            {
                using StreamReader reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
                try
                {
                    while (await reader.ReadLineAsync() is string line)
                    {
                        LiveMessage message = LiveJson.Parse(line)!;
                        lock (Requests) Requests.Add(message.Op);
                        if (legacy)
                        {
                            if (flowOnly && message.Op == "flow")
                                Call(Property<object>(peer!, "Output"), "Send", new LiveMessage { Op = "flow", Request = message.Request, FlowVersion = 1 });
                            continue;
                        }
                        if (message.Op == "attach")
                        {
                            Assert.True((bool)Call(Daemon, "PrepareOutput", peer!, message)!);
                            Field(Daemon, "viewers")!.GetType().GetMethod("Add")!.Invoke(Field(Daemon, "viewers"), new[] { peer });
                            Daemon.GetType().GetField("id", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Daemon, "pane");
                            Daemon.GetType().GetMethod("Send", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new[] { peer, new LiveMessage { Op = "opened", Id = "pane", Found = true, Pid = 123 } });
                            admitted.TrySetResult();
                            if (InitialOutput is string initial) Call(Daemon, "OnOutput", initial);
                        }
                        else if (message.Op == "type" && EncodedTypeShell is { } typedShell)
                            Call(Daemon, "QueueInput", peer!, message, typedShell, message.Data ?? string.Empty, true);
                        else if ((bool)Call(Daemon, "Handle", peer!, message)!) break;
                    }
                }
                catch (Exception error) when (error is IOException or ObjectDisposedException) { }
                finally { Call(peer!, "Close"); }
            }

            public void AddViewer(Stream transport, long budget = 64L * 1024 * 1024)
            {
                Type peerType = Live.GetType("AgShell.Live.PaneDaemon+Client")!;
                Type callbackType = peerType.GetConstructors()[0].GetParameters()[2].ParameterType;
                Delegate disconnected = Delegate.CreateDelegate(callbackType, Daemon, Daemon.GetType().GetMethod("Disconnect", BindingFlags.Instance | BindingFlags.NonPublic)!);
                object client = Activator.CreateInstance(peerType, new object[] { transport, companions.Count + 2, disconnected, budget })!;
                object monitor = Field(Daemon, "sync")!;
                lock (monitor)
                {
                    ((IList)Field(Daemon, "clients")!).Add(client);
                    Assert.True((bool)Call(Daemon, "PrepareOutput", client, new LiveMessage { Op = "attach", Id = "pane" })!);
                    Field(Daemon, "viewers")!.GetType().GetMethod("Add")!.Invoke(Field(Daemon, "viewers"), new[] { client });
                }
                companions.Add((client, (Task)Call(client, "WriteLoopAsync")!, transport));
            }

            public async Task OverflowLegacyAsync(AgShell.Pty.PseudoConsoleSession shell)
            {
                int before = ViewerCount;
                AddViewer(new MemoryStream());
                Assert.Equal(before + 1, ViewerCount);
                Call(Daemon, "QueueInput", companions[^1].Peer, new LiveMessage { Op = "write", Id = "pane" }, shell, new string('x', 16384), false);
                await companions[^1].Writing.WaitAsync(Deadline);
                Assert.Equal(before, ViewerCount);
            }

            public void SetLeader() => Daemon.GetType().GetField("leader", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Daemon, peer);

            public int Injecting => (int)peer!.GetType().GetField("Injecting")!.GetValue(peer)!;
            public int ViewerCount => Property<int>(Field(Daemon, "viewers")!, "Count");
            public void SendAck(string id, string sequence, string pane = "pane") => Call(Daemon, "Handle", peer!, new LiveMessage { Op = "consumed", Id = pane, FlowId = id, FlowSequence = sequence });
            public void ResetGeneration()
            {
                Assert.True((bool)Call(Daemon, "PrepareOutput", peer!, new LiveMessage { Op = "attach", Id = "pane", FlowVersion = OutputFlow.Version, IoVersion = 1 })!);
                Daemon.GetType().GetMethod("Send", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new[] { peer, new LiveMessage { Op = "opened", Id = "pane", Found = true, Pid = 123 } });
            }

            public Task ProduceAsync(string chunk, int count)
            {
                Task producing = Task.Run(() =>
                {
                    for (int i = 0; i < count; i++)
                    {
                        if (((CancellationTokenSource)Field(Daemon, "stop")!).IsCancellationRequested) break;
                        Call(Daemon, "OnOutput", chunk);
                    }
                });
                producers.Add(producing);
                return producing;
            }

            public List<object> Flush()
            {
                List<object> packets = new List<object>();
                MethodInfo method = Host.GetType().GetMethod("Flush")!;
                method.Invoke(Host, new object[] { Adapt(method.GetParameters()[0].ParameterType, (key, packet) => { Assert.Equal(Key, key); packets.Add(packet); }) });
                return packets;
            }
            public OutputAcknowledgement Ack(object packet) => (OutputAcknowledgement)Call(Host, "Acknowledge", Property<string>(packet, "StreamId"), Property<string>(packet, "Sequence"))!;

            public async ValueTask DisposeAsync()
            {
                ((IDisposable)Host).Dispose();
                ((IDisposable)Client).Dispose();
                if (peer is not null) Call(peer, "Close");
                foreach ((object client, Task _, Stream _) in companions) Call(client, "Close");
                ((CancellationTokenSource)Field(Daemon, "stop")!).Cancel();
                pipe.Dispose();
                try { await Task.WhenAll(producers.Concat(companions.Select(item => item.Writing)).Append(reading).Append(writing).Append((Task)Field(Daemon, "outputPump")!)).WaitAsync(Deadline); }
                catch (Exception error) when (error is IOException or ObjectDisposedException) { }
            }
        }
    }
}
