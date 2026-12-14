using System.Reflection;
using AgShell.Core;

namespace AgShell.App.Tests
{
    public sealed class QuickPanelLifetimeTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task HidePreservesInitializationAndShellEvenWhenInitializationFails(bool fault)
        {
            QuickPanel panel = new QuickPanel(null!);
            SessionHost host = (SessionHost)Field("host").GetValue(panel)!;
            FakePane shell = new FakePane();
            PaneKey key = new PaneKey(Guid.Empty, PaneRole.Quick);
            typeof(SessionHost).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(host, new object[] { key, shell, false });
            TaskCompletionSource created = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int disposed = 0;
            int configured = 0;
            int errors = 0;
            WebViewInitialization initialization = new WebViewInitialization(() => true, () => disposed++);
            Field("initialization").SetValue(panel, initialization);
            typeof(QuickPanel).GetProperty("Shown")!.SetValue(panel, true);
            typeof(QuickPanel).GetProperty("Pinned")!.SetValue(panel, true);
            Task loading = initialization.StartAsync(async () => { await created.Task; return 1; },
                _ => Task.CompletedTask, () => configured++, () => errors++);
            panel.Hide();
            panel.SetShown(false, pinned: false);
            Assert.False(panel.Shown);
            Assert.False(panel.Pinned);
            Assert.Same(initialization, Field("initialization").GetValue(panel));
            Assert.True(panel.Running);
            Assert.Equal(0, disposed);
            Assert.Equal(0, shell.Detaches);
            if (fault) created.SetException(new InvalidOperationException());
            else created.SetResult();
            await loading.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(fault ? 1 : 0, errors);
            Assert.Equal(fault ? 0 : 1, configured);
            Assert.True(panel.Running);
            Assert.Equal(0, shell.Detaches);
            panel.Dispose();
            panel.Dispose();
            Assert.Equal(1, disposed);
            Assert.Equal(1, shell.Detaches);
            Assert.False(panel.Running);
            panel.SetShown(true, pinned: false);
            Assert.False(panel.Shown);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public async Task DisposeDuringEitherAwaitPreventsLateConfigurationAndErrorUi(bool ensuring, bool fault)
        {
            QuickPanel panel = new QuickPanel(null!);
            TaskCompletionSource<int> created = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource ensured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int releases = 0;
            WebViewInitialization initialization = new WebViewInitialization(() => true, () => releases++);
            Field("initialization").SetValue(panel, initialization);
            Task loading = initialization.StartAsync(() => created.Task, _ =>
            {
                entered.SetResult();
                return ensured.Task;
            }, () => Assert.Fail("Configured a disposed panel"), () => Assert.Fail("Displayed failure on a disposed panel"));
            if (ensuring)
            {
                created.SetResult(1);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            }

            panel.Dispose();
            if (ensuring)
            {
                if (fault) ensured.SetException(new InvalidOperationException());
                else ensured.SetResult();
            }
            else
            {
                if (fault) created.SetException(new InvalidOperationException());
                else created.SetResult(1);
            }

            await loading.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, releases);
            Assert.Null(Field("initialization").GetValue(panel));
            Assert.False(panel.Shown);
        }

        private static FieldInfo Field(string name) => typeof(QuickPanel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

        private sealed class FakePane : IPaneProcess
        {
            public int Detaches;
            public event Action<string>? Output { add { } remove { } }
            public event Action<int>? Exited { add { } remove { } }
            public int ProcessId => 0;
            public void Write(string text) { }
            public void Resize(int columns, int rows) { }
            public void Detach() => Detaches++;
            public void Dispose() => Detaches++;
        }
    }
}
