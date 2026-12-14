using System.IO;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App.Tests
{
    public sealed class PaneRestartTests
    {
        [Theory]
        [InlineData("swap")]
        [InlineData("close")]
        [InlineData("promote")]
        [InlineData("pending-close")]
        [InlineData("replace-shell")]
        public async Task CaptureCannotStopOrClearAChangedTarget(string change)
        {
            Fixture fixture = new Fixture();
            Task<(string? Error, ControlRestartReceipt? Receipt)> run = fixture.Run();
            fixture.Change(change);
            fixture.Captured.SetResult(fixture.Observation);
            Assert.NotNull((await run).Error);
            Assert.Empty(fixture.Stopped);
            Assert.Empty(fixture.Closed);
            Assert.Empty(fixture.Started);
            Assert.Equal(0, fixture.JobKills);
            fixture.AssertNeighbor();
        }

        [Theory]
        [InlineData("swap", true)]
        [InlineData("promote", true)]
        [InlineData("swap", false)]
        [InlineData("promote", false)]
        public async Task JobWaitFollowsIdentityForReplayAndFailureClose(string change, bool ended)
        {
            Fixture fixture = new Fixture { JobEnded = ended };
            Task<(string? Error, ControlRestartReceipt? Receipt)> run = fixture.Run(command: null);
            fixture.Captured.SetResult(fixture.Observation);
            await fixture.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));
            fixture.Change(change);
            Assert.Contains("already restarting", (await fixture.Run()).Error);
            fixture.JobGate.SetResult();
            (string? error, ControlRestartReceipt? receipt) = await run.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(new[] { fixture.Identity }, fixture.Stopped);
            if (ended)
            {
                Assert.Null(error);
                Assert.Equal(fixture.Identity, receipt!.PaneId);
                Assert.Equal(new[] { "vim", "notes.txt" }, receipt.ReplayedArgv);
                Assert.Equal(new[] { fixture.Identity }, fixture.Started);
                Assert.Equal(new PaneRestart.Launch("vim notes.txt", @"C:\work"), fixture.Replayed);
                Assert.Empty(fixture.Closed);
            }
            else
            {
                Assert.NotNull(error);
                Assert.Null(receipt);
                Assert.Equal(new[] { fixture.Identity }, fixture.Closed);
                Assert.Empty(fixture.Started);
            }

            Assert.False(fixture.Restart.HasLaunch(fixture.Identity));
            fixture.AssertNeighbor();
        }

        [Theory]
        [InlineData("close")]
        [InlineData("pending-close")]
        [InlineData("replace-shell")]
        public async Task ChangedTargetDuringJobWaitNeverEndsAnotherJobOrReplays(string change)
        {
            Fixture fixture = new Fixture();
            Task<(string? Error, ControlRestartReceipt? Receipt)> run = fixture.Run();
            fixture.Captured.SetResult(fixture.Observation);
            await fixture.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));
            fixture.Change(change);
            fixture.JobGate.SetResult();
            Assert.NotNull((await run).Error);
            Assert.Equal(0, fixture.JobKills);
            Assert.Empty(fixture.Started);
            Assert.Empty(fixture.Closed);
            fixture.AssertNeighbor();
        }

        [Fact]
        public async Task SameIdentityRejectsConcurrentRestartAndFinallyReleasesAfterCancellation()
        {
            Fixture fixture = new Fixture();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            Task<(string? Error, ControlRestartReceipt? Receipt)> first = fixture.Run(cancellation: cancellation.Token);
            Assert.Contains("already restarting", (await fixture.Run()).Error);
            cancellation.Cancel();
            Assert.Contains("cancelled", (await first).Error);
            fixture.Captured.SetResult(fixture.Observation);
            fixture.JobGate.SetResult();
            Assert.Null((await fixture.Run(command: "echo explicit")).Error);
            Assert.Equal(new PaneRestart.Launch("echo explicit", null), fixture.Replayed);
            Assert.Single(fixture.Started);
            fixture.AssertNeighbor();
        }

        [Fact]
        public async Task CaptureErrorReleasesOwnershipAndPendingReplayIsRemovedOnStartError()
        {
            Fixture fixture = new Fixture();
            Task<(string? Error, ControlRestartReceipt? Receipt)> first = fixture.Run();
            fixture.Captured.SetException(new IOException("capture failed"));
            Assert.Contains("capture failed", (await first).Error);
            Assert.DoesNotContain("already restarting", (await fixture.Run()).Error);

            Fixture start = new Fixture { FailStart = true };
            start.Captured.SetResult(start.Observation);
            start.JobGate.SetResult();
            Assert.Contains("start failed", (await start.Run()).Error);
            Assert.False(start.Restart.HasLaunch(start.Identity));
            Assert.DoesNotContain("already restarting", (await start.Run()).Error);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CancellationAndErrorDuringJobWaitReleaseOwnershipWithoutLateEffects(bool cancel)
        {
            Fixture fixture = new Fixture();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            Task<(string? Error, ControlRestartReceipt? Receipt)> run = fixture.Run(cancellation: cancellation.Token);
            fixture.Captured.SetResult(fixture.Observation);
            await fixture.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (cancel)
            {
                cancellation.Cancel();
            }
            else
            {
                fixture.JobGate.SetException(new IOException("job wait failed"));
            }

            Assert.NotNull((await run).Error);
            fixture.JobGate.TrySetResult();
            Assert.False(fixture.Restart.IsRestarting(fixture.Identity));
            Assert.False(fixture.Restart.HasLaunch(fixture.Identity));
            Assert.Empty(fixture.Started);
            Assert.Empty(fixture.Closed);
            Assert.Equal(0, fixture.JobKills);
            fixture.AssertNeighbor();
        }

        [Fact]
        public async Task PendingReplayExpiresWhenNoNewShellArrives()
        {
            Fixture fixture = new Fixture { DeferStart = true };
            fixture.Captured.SetResult(fixture.Observation);
            fixture.JobGate.SetResult();
            Assert.Contains("no new one", (await fixture.Run()).Error);
            Assert.Null(fixture.Restart.TakeLaunch(fixture.Session, PaneRole.Split));
            Assert.False(fixture.Restart.IsRestarting(fixture.Identity));
            fixture.AssertNeighbor();
        }

        [Fact]
        public async Task InitialShellWaitKeepsTheCapturedShellAndPaneIdentity()
        {
            TaskCompletionSource tick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Fixture fixture = new Fixture(initialPid: 0, tick: token => tick.Task.WaitAsync(token));
            Task<(string? Error, ControlRestartReceipt? Receipt)> run = fixture.Run();
            fixture.Change("swap");
            tick.SetResult();
            Assert.NotNull((await run).Error);
            Assert.Empty(fixture.Stopped);
            Assert.False(fixture.Restart.IsRestarting(fixture.Identity));
            fixture.AssertNeighbor();
        }

        [Fact]
        public async Task ReceiptTracksTheFreshShellAcrossASwapAndRejectsAReplacement()
        {
            foreach (bool replace in new[] { false, true })
            {
                Fixture fixture = new Fixture();
                fixture.Captured.SetResult(fixture.Observation);
                fixture.JobGate.SetResult();
                fixture.AfterStart = () => fixture.Change(replace ? "replace-shell" : "swap");
                (string? error, ControlRestartReceipt? receipt) = await fixture.Run();
                if (replace)
                {
                    Assert.NotNull(error);
                    Assert.Null(receipt);
                }
                else
                {
                    Assert.Null(error);
                    Assert.Equal(fixture.Identity, receipt!.PaneId);
                }

                fixture.AssertNeighbor();
            }
        }

        [Fact]
        public async Task RealJobWaitChecksOwnershipImmediatelyBeforeEndJob()
        {
            bool current = true;
            int ticks = 0;
            int kills = 0;
            Assert.False(await PaneRestart.WaitForProgramAsync(() => current, () => true, () => kills++, () =>
            {
                if (++ticks == 10)
                {
                    current = false;
                }

                return Task.CompletedTask;
            }));
            Assert.Equal(0, kills);
            Assert.False(await PaneRestart.WaitForProgramAsync(() => true, () => true, () => kills++, () => Task.CompletedTask));
            Assert.Equal(1, kills);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task WslJobWaitRechecksOwnershipBeforeStartingTheKillPhase(bool changes)
        {
            bool current = true;
            int calls = 0;
            bool ended = await ProcessTree.WslJobEnded("test-distribution", new[] { new ProcessTree.JobProcess(123, 456) }, () => current, (start, timeout) =>
            {
                Assert.Equal(TimeSpan.FromSeconds(6), timeout);
                Assert.Equal("123:456", start.ArgumentList.Last());
                Assert.Equal(calls == 0 ? "wait" : "kill", start.ArgumentList[start.ArgumentList.Count - 2]);
                calls++;
                current = !changes;
                return Task.FromResult<ProcessOutput?>(new ProcessOutput(calls == 1 ? "running" : "ended", "", 0, false));
            });
            Assert.Equal(!changes, ended);
            Assert.Equal(changes ? 1 : 2, calls);
        }

        private sealed class Fixture
        {
            public readonly AppModel Model = new AppModel();
            public readonly Session Session;
            public readonly string Identity;
            private readonly string neighbor;
            private readonly object neighborShell = new object();
            private readonly Dictionary<PaneKey, (object Shell, int Pid)> shells = new Dictionary<PaneKey, (object, int)>();
            public readonly TaskCompletionSource<PaneRestart.Observation?> Captured = new TaskCompletionSource<PaneRestart.Observation?>(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource JobGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly List<string> Stopped = new List<string>();
            public readonly List<string> Started = new List<string>();
            public readonly List<string> Closed = new List<string>();
            public readonly PaneRestart Restart;
            public PaneRestart.Launch? Replayed;
            public bool JobEnded = true;
            public bool FailStart;
            public bool DeferStart;
            public int JobKills;
            public Action? AfterStart;
            public PaneRestart.Observation Observation => new PaneRestart.Observation(new RestartReplay.Observation(("vim.exe", "vim notes.txt", @"C:\work"), null), new List<ProcessTree.JobProcess>());

            public Fixture(int initialPid = 101, Func<CancellationToken, Task>? tick = null)
            {
                Workspace workspace = Model.AddWorkspace("test");
                Session = Model.AddSession(workspace.Id, "cmd", null);
                Model.SetSplit(Session.Id, true);
                Identity = Model.PaneIdFor(Session.Id, PaneRole.Split);
                neighbor = Model.PaneIdFor(Session.Id, PaneRole.Main);
                shells[new PaneKey(Session.Id, PaneRole.Split)] = (new object(), initialPid);
                shells[new PaneKey(Session.Id, PaneRole.Main)] = (neighborShell, 102);
                Restart = new PaneRestart
                {
                    FindSession = Model.FindSession,
                    Shell = key => shells.TryGetValue(key, out (object Shell, int Pid) entry) ? entry.Shell : null,
                    ProcessId = key => shells.TryGetValue(key, out (object Shell, int Pid) entry) ? entry.Pid : null,
                    Capture = (_, _, _, _) => Captured.Task,
                    WaitForJob = async (_, current) =>
                    {
                        Waiting.TrySetResult();
                        await JobGate.Task;
                        if (!current())
                        {
                            return false;
                        }

                        return await PaneRestart.WaitForProgramAsync(current, () => !JobEnded, () => JobKills++, () => Task.CompletedTask);
                    },
                    Denylist = () => new HashSet<string>(),
                    Stop = key =>
                    {
                        Stopped.Add(Model.PaneIdFor(key.SessionId, key.Pane));
                        shells.Remove(key);
                        Model.ClearPaneOwnedState(key.SessionId, key.Pane);
                    },
                    Close = key => Closed.Add(Model.PaneIdFor(key.SessionId, key.Pane)),
                    Start = key =>
                    {
                        if (DeferStart)
                        {
                            return;
                        }

                        if (FailStart)
                        {
                            throw new IOException("start failed");
                        }

                        Replayed = Restart!.TakeLaunch(Session, key.Pane);
                        Assert.NotNull(Replayed);
                        Started.Add(Model.PaneIdFor(key.SessionId, key.Pane));
                        shells[key] = (new object(), 201);
                        Restart.RecordStarted(Session, key.Pane, shells[key].Shell);
                        AfterStart?.Invoke();
                    },
                    Tick = tick ?? (_ => Task.CompletedTask),
                };
            }

            public Task<(string? Error, ControlRestartReceipt? Receipt)> Run(string? command = "echo explicit", CancellationToken cancellation = default)
            {
                PaneRole role = AppModel.PaneOfId(Session, Identity) ?? PaneRole.Split;
                return Restart.RunAsync(Session, role, Identity, command, cancellation);
            }

            public void Change(string change)
            {
                PaneKey main = new PaneKey(Session.Id, PaneRole.Main);
                PaneKey split = new PaneKey(Session.Id, PaneRole.Split);
                switch (change)
                {
                    case "swap":
                        shells.Remove(main, out (object Shell, int Pid) a);
                        shells.Remove(split, out (object Shell, int Pid) b);
                        if (a.Shell is not null) shells[split] = a;
                        if (b.Shell is not null) shells[main] = b;
                        Model.SwapPanes(Session.Id);
                        break;
                    case "close": Model.CloseSplit(Session.Id); shells.Remove(split); break;
                    case "pending-close": Model.SoftCloseSessions(new[] { Session.Id }); break;
                    case "promote":
                        shells.Remove(main);
                        if (shells.Remove(split, out (object Shell, int Pid) promoted)) shells[main] = promoted;
                        Model.PromoteSplit(Session.Id);
                        break;
                    case "replace-shell": shells[new PaneKey(Session.Id, AppModel.PaneOfId(Session, Identity)!.Value)] = (new object(), 101); break;
                }
            }

            public void AssertNeighbor()
            {
                Assert.DoesNotContain(neighbor, Stopped);
                Assert.DoesNotContain(neighbor, Closed);
                Assert.DoesNotContain(neighbor, Started);
                if (AppModel.PaneOfId(Session, neighbor) is PaneRole role)
                {
                    Assert.Same(neighborShell, shells[new PaneKey(Session.Id, role)].Shell);
                }
            }
        }
    }
}
