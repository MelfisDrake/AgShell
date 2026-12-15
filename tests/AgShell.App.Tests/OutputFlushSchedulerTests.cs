using System.Reflection;
using System.Windows.Threading;
using AgShell.App;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App.Tests
{
    public sealed class OutputFlushSchedulerTests
    {
        [Fact]
        public Task IdleHasNoScheduledWorkAndReaderBurstWakesEveryPane()
        {
            return OnDispatcher(() =>
            {
                using Fixture fixture = new Fixture();
                fixture.Scheduler.Start();
                Pump(40);
                int normalPosts = 0;
                DispatcherHookEventHandler posted = (_, args) => { if (args.Operation.Priority == DispatcherPriority.Normal) normalPosts++; };
                Dispatcher.CurrentDispatcher.Hooks.OperationPosted += posted;
                try
                {
                    Pump(80);
                    Assert.Equal(0, normalPosts);
                    Assert.Empty(fixture.Posted);
                    Task.Run(() => fixture.Main.Emit("first😀")).GetAwaiter().GetResult();
                    Pump(40);
                    Assert.Equal("first😀", Assert.Single(fixture.Posted).Packet.Data);
                    fixture.Posted.Clear();
                    normalPosts = 0;
                    Task.Run(() =>
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            fixture.Main.Emit("main" + i);
                            fixture.Hidden.Emit("hidden" + i);
                        }
                    }).GetAwaiter().GetResult();
                    Pump(40);
                    Assert.Equal(16, fixture.Posted.Count);
                    Assert.Equal(8, fixture.Posted.Count(item => item.Key == fixture.MainKey));
                    Assert.Equal(8, fixture.Posted.Count(item => item.Key == fixture.HiddenKey));
                    Assert.InRange(normalPosts, 1, 2);
                    normalPosts = 0;
                    Pump(80);
                    Assert.Equal(0, normalPosts);
                    Assert.Equal(0, fixture.MainFlow.PendingFrames);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.Hooks.OperationPosted -= posted;
                }
            });
        }

        [Fact]
        public Task OutputBeforeReadySurvivesAndCloseUnsubscribesQueuedAndDeferredWork()
        {
            return OnDispatcher(() =>
            {
                using Fixture fixture = new Fixture();
                fixture.Main.Emit("before-ready");
                Pump(30);
                Assert.Empty(fixture.Posted);
                fixture.Scheduler.Start();
                Pump(30);
                Assert.Equal("before-ready", Assert.Single(fixture.Posted).Packet.Data);
                fixture.Main.Emit("queued-at-close");
                fixture.Scheduler.Dispose();
                fixture.Scheduler.Dispose();
                fixture.Scheduler.Start();
                Pump(40);
                Assert.Single(fixture.Posted);
                Assert.Null(typeof(SessionHost).GetField("OutputPending", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fixture.Host));
                fixture.Main.Emit("after-close");
                Pump(40);
                Assert.Single(fixture.Posted);
            });
        }

        [Fact]
        public Task AppendDuringFlushAndAfterLastTakeCannotLoseWakeupOrPaneIdentity()
        {
            return OnDispatcher(() =>
            {
                using Fixture fixture = new Fixture();
                bool appended = false;
                fixture.OnPost = (_, packet) =>
                {
                    if (appended) return;
                    appended = true;
                    Task.Run(() => fixture.Main.Emit("during-flush")).GetAwaiter().GetResult();
                    fixture.Hidden.Emit("reentrant-callback");
                };
                fixture.Main.Emit("first");
                fixture.Host.Swap(fixture.MainKey, fixture.HiddenKey);
                fixture.Scheduler.Start();
                Pump(50);
                Assert.Equal(new[] { "first", "during-flush" }, fixture.Posted.Where(item => item.Key == fixture.HiddenKey).Select(item => item.Packet.Data));
                Assert.Equal("reentrant-callback", Assert.Single(fixture.Posted, item => item.Key == fixture.MainKey).Packet.Data);
                fixture.Host.Move(fixture.HiddenKey, fixture.MainKey);
                fixture.Main.Emit("after-last-take");
                Pump(40);
                Assert.Equal("after-last-take", fixture.Posted[^1].Packet.Data);
                Assert.Equal(fixture.MainKey, fixture.Posted[^1].Key);
                Assert.Equal(0, fixture.MainFlow.PendingFrames);
            });
        }

        [Fact]
        public Task RapidAppendsDrainInOrderAndLeaveNoPeriodicWork()
        {
            return OnDispatcher(() =>
            {
                using Fixture fixture = new Fixture();
                fixture.Scheduler.Start();
                Pump(40);
                fixture.Main.Emit("first");
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                Assert.Single(fixture.Posted);
                fixture.Main.Emit("batch-a");
                fixture.Main.Emit("batch-b");
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
                fixture.Main.Emit("while-deferred");
                Pump(40);
                Assert.Equal(new[] { "first", "batch-a", "batch-b", "while-deferred" }, fixture.Posted.Select(item => item.Packet.Data));
                int operations = 0;
                DispatcherHookEventHandler posted = (_, args) => { if (args.Operation.Priority == DispatcherPriority.Normal) operations++; };
                Dispatcher.CurrentDispatcher.Hooks.OperationPosted += posted;
                try { Pump(60); Assert.Equal(0, operations); }
                finally { Dispatcher.CurrentDispatcher.Hooks.OperationPosted -= posted; }
                fixture.Main.Emit("queued-close");
                fixture.Scheduler.Dispose();
                Pump(40);
                Assert.Equal(4, fixture.Posted.Count);
            });
        }

        [Fact]
        public Task ConsumptionCreditAndFinalExitRemainIndependentOfIdleScheduler()
        {
            return OnDispatcher(() =>
            {
                using Fixture fixture = new Fixture();
                fixture.Acknowledge = false;
                fixture.Scheduler.Start();
                int exits = 0;
                fixture.Host.Exited += (_, _) => Interlocked.Increment(ref exits);
                for (int i = 0; i < OutputFlow.MaximumFrames; i++) fixture.Main.Emit("frame" + i);
                fixture.Main.Exit();
                Pump(40);
                Assert.Equal(OutputFlow.MaximumFrames, fixture.Posted.Count);
                Assert.Equal(OutputFlow.MaximumFrames, fixture.MainFlow.PendingFrames);
                Assert.Equal(0, Volatile.Read(ref exits));
                Task blocked = Task.Run(() => fixture.Main.Emit("after-credit"));
                Assert.False(blocked.Wait(30));
                OutputPacket first = fixture.Posted[0].Packet;
                Assert.Equal(OutputAcknowledgement.Accepted, fixture.Host.Acknowledge(first.StreamId, first.Sequence));
                Assert.True(blocked.Wait(TimeSpan.FromSeconds(1)));
                Pump(40);
                Assert.Equal("after-credit", fixture.Posted[^1].Packet.Data);
                foreach ((PaneKey key, OutputPacket packet) in fixture.Posted.Skip(1))
                    Assert.Equal(OutputAcknowledgement.Accepted, fixture.Host.Acknowledge(packet.StreamId, packet.Sequence));
                Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref exits) == 1, TimeSpan.FromSeconds(1)));
                Assert.Equal(0, fixture.MainFlow.PendingFrames);
            });
        }

        private static Task OnDispatcher(Action check)
        {
            TaskCompletionSource done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Thread thread = new Thread(() =>
            {
                try { check(); done.TrySetResult(); }
                catch (Exception error) { done.TrySetException(error); }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        private static void Pump(int milliseconds)
        {
            DispatcherFrame frame = new DispatcherFrame();
            DispatcherTimer end = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            end.Tick += (_, _) => { end.Stop(); frame.Continue = false; };
            end.Start();
            Dispatcher.PushFrame(frame);
        }

        private sealed class Fixture : IDisposable
        {
            public readonly SessionHost Host = new SessionHost();
            public readonly FakePane Main = new FakePane();
            public readonly FakePane Hidden = new FakePane();
            public readonly PaneKey MainKey = new PaneKey(Guid.NewGuid(), PaneRole.Main);
            public readonly PaneKey HiddenKey = new PaneKey(Guid.NewGuid(), PaneRole.Split);
            public readonly List<(PaneKey Key, OutputPacket Packet)> Posted = new List<(PaneKey, OutputPacket)>();
            public readonly OutputFlushScheduler Scheduler;
            public bool Acknowledge = true;
            public Action<PaneKey, OutputPacket>? OnPost;

            public Fixture()
            {
                MethodInfo add = typeof(SessionHost).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic)!;
                add.Invoke(Host, new object[] { MainKey, Main, false });
                add.Invoke(Host, new object[] { HiddenKey, Hidden, false });
                MainFlow = (OutputFlow)Host.Shell(MainKey)!.GetType().GetProperty("Flow")!.GetValue(Host.Shell(MainKey))!;
                Scheduler = new OutputFlushScheduler(Host, Dispatcher.CurrentDispatcher, (key, packet) =>
                {
                    Posted.Add((key, packet));
                    OnPost?.Invoke(key, packet);
                    if (Acknowledge) Assert.Equal(OutputAcknowledgement.Accepted, Host.Acknowledge(packet.StreamId, packet.Sequence));
                });
            }

            public OutputFlow MainFlow { get; }
            public void Dispose() { Scheduler.Dispose(); Host.Dispose(); }
        }

        private sealed class FakePane : IPaneProcess
        {
            public event Action<string>? Output;
            public event Action<int>? Exited;
            public int ProcessId => 0;
            public void Emit(string text) => Output?.Invoke(text);
            public void Exit() => Exited?.Invoke(0);
            public void Write(string text) { }
            public void Resize(int columns, int rows) { }
            public void Detach() { }
            public void Dispose() { }
        }
    }
}
