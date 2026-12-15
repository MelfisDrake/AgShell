using System.Threading.Channels;
using AgShell.Protocol;
using AgShell.Pty;

namespace AgShell.Live
{
    internal sealed partial class PaneDaemon
    {
        private readonly Channel<OutputWork> outputWork = Channel.CreateBounded<OutputWork>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        private int outputPumpStarted;
        private Task outputPump = Task.CompletedTask;

        private bool PrepareOutput(Client client, LiveMessage message)
        {
            lock (sync)
            {
                if (message.FlowVersion is null)
                {
                    log.Info("legacy output client=" + client.Number);
                    return client.Flow is null;
                }
                if (message.FlowVersion != OutputFlow.Version || message.IoVersion != 1 || !client.NegotiatedFlow)
                {
                    Send(client, new LiveMessage { Op = "error", Request = message.Request, Error = "output-flow-v1-required" });
                    client.Close();
                    return false;
                }
                if (client.Flow is { ReplayPending: true })
                {
                    Send(client, new LiveMessage { Op = "error", Request = message.Request, Error = "output-replay-busy" });
                    client.Close();
                    return false;
                }
                client.Flow?.Close();
                client.Flow = new PaneOutputStream(client.Output, message.Id ?? id, () => log.Warn("output consumption stalled client=" + client.Number));
                return true;
            }
        }

        private async Task QueueOutputAsync(string text, bool injected, CancellationToken cancellation = default)
        {
            if (Interlocked.CompareExchange(ref outputPumpStarted, 1, 0) == 0) outputPump = Task.Run(PumpOutputAsync);
            using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellation);
            OutputWork work = new OutputWork(text, injected, cancellation);
            await outputWork.Writer.WriteAsync(work, waiting.Token).ConfigureAwait(false);
            await work.Completed.Task.WaitAsync(waiting.Token).ConfigureAwait(false);
        }

        private async Task PumpOutputAsync()
        {
            try
            {
                await foreach (OutputWork work in outputWork.Reader.ReadAllAsync(stop.Token).ConfigureAwait(false))
                {
                    try
                    {
                        if (work.Cancellation.IsCancellationRequested) { work.Completed.TrySetCanceled(); continue; }
                        List<(Client Client, PaneOutputStream? Flow)> targets;
                        string replies;
                        lock (sync)
                        {
                            terminal?.Write(work.Text);
                            SetPwd();
                            hasPtyOutput = true;
                            screenRevision++;
                            targets = viewers.Select(client => (client, client.Flow)).ToList();
                            replies = viewers.Count == 0 && !work.Injected ? DeviceAttributes.Respond(work.Text) : string.Empty;
                        }
                        foreach ((Client client, PaneOutputStream? flow) in targets)
                        {
                            if (flow is not null) await flow.WriteAsync(work.Text).ConfigureAwait(false);
                            else Send(client, new LiveMessage { Op = "output", Id = id, Data = work.Text });
                        }
                        if (replies.Length > 0)
                        {
                            try { pty?.Write(replies); }
                            catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
                            { log.Warn("device attributes reply failed err=" + error.GetType().Name); }
                        }
                        work.Completed.TrySetResult();
                    }
                    catch (Exception error)
                    {
                        work.Completed.TrySetException(error);
                    }
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                while (outputWork.Reader.TryRead(out OutputWork? abandoned)) abandoned.Completed.TrySetCanceled();
            }
        }

        private void StartInject(Client client, LiveMessage message)
        {
            if (Interlocked.CompareExchange(ref client.Injecting, 1, 0) != 0)
            {
                Send(client, new LiveMessage { Op = "injected", Id = message.Id, Request = message.Request, Found = false, Error = "output-injection-busy" });
                return;
            }
            _ = InjectAsync(client, message);
        }

        private async Task InjectAsync(Client client, LiveMessage message)
        {
            bool running;
            lock (sync) { running = pty is not null; }
            try
            {
                await QueueOutputAsync(message.Data ?? string.Empty, true, client.Requests.Token).ConfigureAwait(false);
                lock (sync)
                {
                    if (viewers.Count > 0 && LeaderSize() is { } size) Repaint(size.Columns, size.Rows);
                }
                Send(client, new LiveMessage { Op = "injected", Id = message.Id, Request = message.Request, Found = running });
            }
            catch (OperationCanceledException) { }
            finally { Volatile.Write(ref client.Injecting, 0); }
        }

        private async Task DrainExitedAsync(PseudoConsoleSession shell, int code)
        {
            lock (sync) { shellEnded = true; }
            await shell.OutputClosed.ConfigureAwait(false);
            List<PaneOutputStream> streams;
            lock (sync) { streams = viewers.Select(client => client.Flow).OfType<PaneOutputStream>().ToList(); }
            foreach (PaneOutputStream stream in streams)
            {
                await stream.Replayed.ConfigureAwait(false);
                await stream.Window.Drained.ConfigureAwait(false);
            }
            OnExited(code);
        }

        private sealed record OutputWork(string Text, bool Injected, CancellationToken Cancellation)
        {
            public TaskCompletionSource Completed { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        internal sealed class PaneOutputStream
        {
            private readonly PeerOutput target;
            private readonly string pane;
            private readonly TaskCompletionSource opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            public PaneOutputStream(PeerOutput target, string pane, Action stalled)
            {
                this.target = target;
                this.pane = pane;
                Window.Stalled += stalled;
            }
            public string Id { get; } = Guid.NewGuid().ToString("N");
            public string PaneId => pane;
            public OutputFlow Window { get; } = new OutputFlow();
            public Task Replayed { get; private set; } = Task.CompletedTask;
            public bool ReplayPending => !Replayed.IsCompleted;
            public void Opened() => opened.TrySetResult();
            public void Replay(string? text) { Replayed = text is null ? Task.CompletedTask : Task.Run(() => WriteChunksAsync(text)); }
            public async Task WriteAsync(string text)
            {
                await Replayed.ConfigureAwait(false);
                await WriteChunksAsync(text).ConfigureAwait(false);
            }
            private async Task WriteChunksAsync(string text)
            {
                await opened.Task.ConfigureAwait(false);
                for (int offset = 0; offset < text.Length;)
                {
                    int length = Math.Min(OutputFlow.ChunkCharacters, text.Length - offset);
                    if (offset + length < text.Length && char.IsHighSurrogate(text[offset + length - 1])) length--;
                    string? sequence = await Window.ReserveAsync(length).ConfigureAwait(false);
                    if (sequence is null) return;
                    string chunk = text.Substring(offset, length);
                    Window.Publish(sequence);
                    target.Send(new LiveMessage { Op = "output", Id = pane, Data = chunk, FlowId = Id, FlowSequence = sequence });
                    offset += length;
                }
            }
            public void Close() { Window.Close(); opened.TrySetResult(); }
        }
    }
}
