using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App
{
    internal sealed class PaneRestart
    {
        internal sealed record Observation(RestartReplay.Observation Replay, List<ProcessTree.JobProcess> Job, string? Distribution = null);
        internal sealed record Launch(string Line, string? Directory);

        private readonly Dictionary<string, (Session Session, object Token)> operations = new Dictionary<string, (Session, object)>();
        private readonly Dictionary<string, object> startedShells = new Dictionary<string, object>();
        private readonly Dictionary<string, (Session Session, Launch Launch)> pending = new Dictionary<string, (Session, Launch)>();

        public required Func<Guid, Session?> FindSession { get; init; }
        public required Func<PaneKey, object?> Shell { get; init; }
        public required Func<PaneKey, int?> ProcessId { get; init; }
        public required Func<Session, PaneRole, int, string?, Task<Observation?>> Capture { get; init; }
        public required Func<Observation, Func<bool>, Task<bool>> WaitForJob { get; init; }
        public required Func<HashSet<string>> Denylist { get; init; }
        public required Action<PaneKey> Stop { get; init; }
        public required Action<PaneKey> Close { get; init; }
        public required Action<PaneKey> Start { get; init; }
        public Func<CancellationToken, Task> Tick { get; init; } = token => Task.Delay(100, token);

        public bool HasLaunch(string identity) => pending.ContainsKey(identity);
        public bool IsRestarting(string identity) => operations.ContainsKey(identity);

        public void RecordStarted(Session session, PaneRole pane, object? shell)
        {
            string? identity = session.PaneIds.GetValueOrDefault(pane);
            if (identity is not null && shell is not null && !pending.ContainsKey(identity)
                && operations.TryGetValue(identity, out (Session Session, object Token) owner) && ReferenceEquals(owner.Session, session))
            {
                startedShells.TryAdd(identity, shell);
            }
        }

        public Launch? TakeLaunch(Session session, PaneRole pane)
        {
            string? identity = session.PaneIds.GetValueOrDefault(pane);
            if (identity is not null && pending.TryGetValue(identity, out (Session Session, Launch Launch) entry)
                && ReferenceEquals(entry.Session, session) && Current(session, identity) == pane
                && Shell(new PaneKey(session.Id, pane)) is null)
            {
                pending.Remove(identity);
                return entry.Launch;
            }

            return null;
        }

        private PaneRole? Current(Session session, string identity)
        {
            if (!ReferenceEquals(FindSession(session.Id), session))
            {
                return null;
            }

            PaneRole? role = AppModel.PaneOfId(session, identity);
            return role == PaneRole.Main || (role == PaneRole.Split && session.HasSplit) || (role == PaneRole.Scratch && session.ScratchShown) ? role : null;
        }

        internal static async Task<bool> WaitForProgramAsync(Func<bool> current, Func<bool> running, Action kill, Func<Task> tick)
        {
            foreach ((int polls, bool kills) in new[] { (10, true), (5, false) })
            {
                for (int attempt = 0; attempt < polls; attempt++)
                {
                    if (!current())
                    {
                        return false;
                    }

                    if (!running())
                    {
                        return true;
                    }

                    await tick();
                }

                if (!current())
                {
                    return false;
                }

                if (kills)
                {
                    kill();
                }
            }

            return current() && !running();
        }

        public async Task<(string? Error, ControlRestartReceipt? Receipt)> RunAsync(Session session, PaneRole pane, string identity, string? command, CancellationToken cancellation = default)
        {
            object operation = new object();
            if (!operations.TryAdd(identity, (session, operation)))
            {
                return ("the pane is already restarting", null);
            }

            PaneKey original = new PaneKey(session.Id, pane);
            object? oldShell = null;
            int? oldPid = null;
            bool Owns() => operations.TryGetValue(identity, out (Session Session, object Token) owner) && ReferenceEquals(owner.Token, operation);
            bool BeforeStop() => Owns() && !cancellation.IsCancellationRequested && Current(session, identity) == pane
                && ReferenceEquals(Shell(original), oldShell) && ProcessId(original) == oldPid;
            PaneKey? EmptyTarget()
            {
                PaneRole? role = Current(session, identity);
                return Owns() && !cancellation.IsCancellationRequested && role is PaneRole found && Shell(new PaneKey(session.Id, found)) is null
                    ? new PaneKey(session.Id, found) : null;
            }

            try
            {
                oldShell = Shell(original);
                oldPid = ProcessId(original);
                for (int attempt = 0; oldPid is not > 0 && attempt < 50; attempt++)
                {
                    if (!BeforeStop())
                    {
                        return ("the pane changed before the restart; nothing was changed", null);
                    }

                    await Tick(cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    if (Current(session, identity) != pane || (oldShell is not null && !ReferenceEquals(Shell(original), oldShell)))
                    {
                        return ("the pane changed before the restart; nothing was changed", null);
                    }

                    oldShell = Shell(original);
                    oldPid = ProcessId(original);
                }

                if (oldShell is null || oldPid is not > 0 || !BeforeStop())
                {
                    return ("the pane's shell is not running", null);
                }

                Observation? observed = await Capture(session, pane, oldPid.Value, command).WaitAsync(cancellation);
                if (!BeforeStop())
                {
                    return ("the pane changed before the restart; nothing was changed", null);
                }

                string? directory = null;
                string? line = command;
                List<string>? replayed = null;
                if (command is null)
                {
                    (string? Line, string? Directory, string? Error) resolved = RestartReplay.Resolve(observed?.Replay ?? default, Denylist());
                    if (resolved.Error is not null)
                    {
                        return (resolved.Error, null);
                    }

                    line = resolved.Line!;
                    directory = resolved.Directory;
                    replayed = MainWindow.SplitCommandLine(line);
                }

                if (observed is null)
                {
                    return ("the process table cannot be read, so the old program could not be tracked; nothing was changed", null);
                }

                if (!BeforeStop())
                {
                    return ("the pane changed before the restart; nothing was changed", null);
                }

                Stop(original);
                bool ended = await WaitForJob(observed, () => EmptyTarget() is not null).WaitAsync(cancellation);
                PaneKey? target = EmptyTarget();
                if (target is null)
                {
                    return ("the pane changed during the restart; nothing was started", null);
                }

                if (!ended)
                {
                    Close(target.Value);
                    return ("the old shell ended but its program is still running; nothing was started and the pane was closed", null);
                }

                pending.Add(identity, (session, new Launch(line!, directory)));
                Start(target.Value);
                for (int attempt = 0; attempt < 100; attempt++)
                {
                    await Tick(cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    PaneRole? role = Current(session, identity);
                    if (!Owns() || role is null)
                    {
                        return ("the pane changed during the restart; no new shell was observed", null);
                    }

                    PaneKey key = new PaneKey(session.Id, role.Value);
                    object? running = Shell(key);
                    object? fresh = startedShells.GetValueOrDefault(identity);
                    if (fresh is not null && !ReferenceEquals(fresh, running))
                    {
                        return ("the pane's shell changed during the restart", null);
                    }

                    if (!pending.ContainsKey(identity) && fresh is not null && ProcessId(key) is int newPid && newPid > 0 && newPid != oldPid)
                    {
                        return (null, new ControlRestartReceipt { PaneId = identity, OldPid = oldPid, NewPid = newPid, ReplayedArgv = replayed });
                    }
                }

                return ("the old shell ended and no new one was observed", null);
            }
            catch (OperationCanceledException)
            {
                return ("the pane restart was cancelled", null);
            }
            catch (Exception error)
            {
                return ("the pane restart failed: " + error.Message, null);
            }
            finally
            {
                pending.Remove(identity);
                startedShells.Remove(identity);
                operations.Remove(identity);
            }
        }
    }
}
