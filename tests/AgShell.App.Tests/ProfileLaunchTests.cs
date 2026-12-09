using System.IO;
using System.Runtime.ExceptionServices;
using AgShell.Protocol;

namespace AgShell.App.Tests
{
    public sealed class ProfileLaunchTests
    {
        [Fact]
        public void RepeatedLaunchReachesOnlyItsProfileAndDoesNotNeedDirectories()
        {
            OnSta(() =>
            {
                string root = Path.Combine(Path.GetTempPath(), "agshell-launch-" + Guid.NewGuid().ToString("N"));
                string first = ControlEndpoint.PipeName(Path.Combine(root, "first"));
                string live = ControlEndpoint.PipeName(Path.Combine(root, "live"));
                List<string[]> firstMessages = new List<string[]>();
                List<string[]> liveMessages = new List<string[]>();
                List<string[]> dockMessages = new List<string[]>();
                using IDisposable firstListener = OpenPaths.Listen(first, items => firstMessages.Add(items.ToArray()), _ => throw new Exception("wrong dock profile"));
                using IDisposable liveListener = OpenPaths.Listen(live, items => liveMessages.Add(items.ToArray()), items => dockMessages.Add(items.ToArray()));

                Assert.True(OpenPaths.Send(live, Array.Empty<string>()));
                Assert.Single(liveMessages);
                Assert.Empty(liveMessages[0]);
                Assert.Empty(firstMessages);
                Assert.True(OpenPaths.Send(live, new[] { @"C:\one folder", @"C:\two" }));
                Assert.Equal(new[] { @"C:\one folder", @"C:\two" }, liveMessages[1]);
                Assert.True(OpenPaths.SendDock(live, new[] { "--dock", "new-window" }));
                Assert.Single(dockMessages);
                Assert.Empty(firstMessages);
                Assert.False(Directory.Exists(root));
            });
        }

        [Fact]
        public void AbsentProfileDoesNotActivateAnotherProfileOrCreateItsState()
        {
            OnSta(() =>
            {
                string root = Path.Combine(Path.GetTempPath(), "agshell-launch-" + Guid.NewGuid().ToString("N"));
                int messages = 0;
                using IDisposable other = OpenPaths.Listen(ControlEndpoint.PipeName(Path.Combine(root, "other")), _ => messages++, _ => messages++);
                string live = Path.Combine(root, "live");
                string pipe = ControlEndpoint.PipeName(live);
                Assert.False(OpenPaths.Send(pipe, Array.Empty<string>()));
                Assert.Equal(0, messages);
                Assert.False(Directory.Exists(root));
                try
                {
                    Assert.Equal(StateDirectoryClaim.Owned, StateDirectoryLock.Acquire(live, out StateDirectoryLock? owner, out _));
                    using (owner)
                    {
                        Assert.Equal(StateDirectoryClaim.HeldByAnother, StateDirectoryLock.Acquire(live, out StateDirectoryLock? second, out _));
                        Assert.Null(second);
                        Assert.False(OpenPaths.Send(pipe, Array.Empty<string>()));
                    }
                    Assert.False(Directory.Exists(Path.Combine(root, "other")));
                    Assert.Equal(StateDirectoryClaim.Owned, StateDirectoryLock.Acquire(live, out StateDirectoryLock? next, out _));
                    next!.Dispose();
                }
                finally
                {
                    Directory.Delete(root, true);
                }
            });
        }

        [Fact]
        public void ListenerRejectingDeliveryDoesNotReportSuccessfulActivation()
        {
            OnSta(() =>
            {
                string name = "agshell-test-" + Guid.NewGuid().ToString("N");
                System.Windows.Interop.HwndSourceParameters parameters = new System.Windows.Interop.HwndSourceParameters("AgShell.Open." + name)
                {
                    ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0,
                };
                using System.Windows.Interop.HwndSource rejecting = new System.Windows.Interop.HwndSource(parameters);
                Assert.False(OpenPaths.Send(name, Array.Empty<string>()));
            });
        }

        private static void OnSta(Action action)
        {
            Exception? failure = null;
            Thread thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "message-only launch test timed out");
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
