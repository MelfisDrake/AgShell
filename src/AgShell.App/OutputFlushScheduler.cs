using System.Diagnostics;
using System.Windows.Threading;

namespace AgShell.App
{
    internal sealed class OutputFlushScheduler : IDisposable
    {
        private readonly SessionHost host;
        private readonly Dispatcher dispatcher;
        private readonly Action<PaneKey, OutputPacket> post;
        private readonly DispatcherTimer timer;
        private readonly Stopwatch sinceFlush = Stopwatch.StartNew();
        private int queued;
        private int disposed;
        private bool ready;

        public OutputFlushScheduler(SessionHost host, Dispatcher dispatcher, Action<PaneKey, OutputPacket> post)
        {
            this.host = host;
            this.dispatcher = dispatcher;
            this.post = post;
            timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
            timer.Tick += OnTick;
            host.OutputPending += Request;
        }

        public void Start()
        {
            dispatcher.VerifyAccess();
            if (Volatile.Read(ref disposed) != 0) return;
            ready = true;
            Request();
        }

        private void Request()
        {
            if (Volatile.Read(ref disposed) != 0 || Interlocked.Exchange(ref queued, 1) != 0) return;
            dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(OnPending));
        }

        private void OnPending()
        {
            Volatile.Write(ref queued, 0);
            if (!ready || Volatile.Read(ref disposed) != 0 || timer.IsEnabled) return;
            long remaining = 10 - sinceFlush.ElapsedMilliseconds;
            if (remaining <= 0)
            {
                Flush();
            }
            else
            {
                timer.Interval = TimeSpan.FromMilliseconds(remaining);
                timer.Start();
            }
        }

        private void OnTick(object? sender, EventArgs args)
        {
            timer.Stop();
            if (Volatile.Read(ref disposed) == 0) Flush();
        }

        private void Flush()
        {
            host.Flush((key, packet) =>
            {
                sinceFlush.Restart();
                post(key, packet);
            });
        }

        public void Dispose()
        {
            dispatcher.VerifyAccess();
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            ready = false;
            host.OutputPending -= Request;
            timer.Stop();
            timer.Tick -= OnTick;
        }
    }
}
