using System.IO;
using System.Reflection;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App.Tests
{
    public sealed class StartupIsolationTests : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "agshell-isolation-" + Guid.NewGuid().ToString("N"));
        private string Standard => Path.Combine(root, "normal", "agshell");
        private string Own => Path.Combine(root, "own");
        private StartupMode Isolated => StartupMode.Parse("1", Own, Standard);

        public void Dispose()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Theory]
        [InlineData("")]
        [InlineData("0")]
        [InlineData("false")]
        [InlineData("true")]
        [InlineData(" 1")]
        [InlineData("1 ")]
        public void InvalidOptInFailsBeforeActivationOrIntegrations(string flag)
        {
            int activation = 0;
            Assert.Throws<ArgumentException>(() =>
            {
                StartupMode mode = StartupMode.Parse(flag, Own, Standard);
                activation++;
                new StartupIntegrations(mode).Run(SharedIntegration.Live, () => activation++);
            });
            Assert.Equal(0, activation);
            Assert.False(Directory.Exists(root));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("relative")]
        public void IsolationRequiresExplicitAbsoluteStateBeforeAnyClaim(string? state)
        {
            Assert.Throws<ArgumentException>(() => StartupMode.Parse("1", state, Standard));
            Assert.False(Directory.Exists(root));
        }

        [Fact]
        public void KnownNormalRootsTheirAncestorsAndChildrenAreRefusedCanonically()
        {
            foreach (string state in new[] { Standard, Standard.ToUpperInvariant(), Standard + Path.DirectorySeparatorChar,
                Path.Combine(Standard, "..", "agshell"), DebugStateDirectory.Sibling(Standard),
                Path.Combine(Standard, "child"), Path.GetDirectoryName(Standard)!, Path.GetPathRoot(Standard)! })
                Assert.Throws<ArgumentException>(() => StartupMode.Parse("1", state, Standard));
            Assert.Equal(Own, Isolated.StateDirectory);
            Assert.Throws<ArgumentException>(() => Isolated.ValidateBinding(Own + "-other"));
            Assert.False(Directory.Exists(root));
        }

        [Fact]
        public void CustomStateWithoutOptInRetainsAllNormalIntegrations()
        {
            StartupMode normal = StartupMode.Parse(null, Own, Standard);
            Assert.False(normal.Isolated);
            normal.ValidateSettings(new AppSettings { RestoreMode = CommandRestore.Live, ConfigDirectory = Standard });
            ExerciseLifecycle(new StartupIntegrations(normal), true);
        }

        [Fact]
        public void ProductionRouterSkipsEveryLifecycleCallbackIncludingCleanupAndLazyConstruction()
        {
            ExerciseLifecycle(new StartupIntegrations(Isolated), false);
            StartupIntegrations integrations = new StartupIntegrations(Isolated);
            Assert.Throws<InvalidOperationException>(integrations.RequireLive);
            Assert.Null(integrations.Run<string>(SharedIntegration.Hotkey, () => throw new Exception("native registration")));
        }

        private static void ExerciseLifecycle(StartupIntegrations router, bool normal)
        {
            Dictionary<SharedIntegration, int> calls = Enum.GetValues<SharedIntegration>().ToDictionary(feature => feature, _ => 0);
            int prune = 0;
            int census = 0;
            int delete = 0;
            int unregister = 0;
            foreach (string phase in new[] { "start", "settings", "events", "additional-window", "shutdown" })
            {
                foreach (SharedIntegration feature in Enum.GetValues<SharedIntegration>())
                    router.Run(feature, () => calls[feature]++);
                router.Run(SharedIntegration.Live, () => { prune++; census++; delete++; });
                if (phase == "shutdown")
                {
                    router.Run(SharedIntegration.Notifications, () => unregister++);
                    router.Run(SharedIntegration.Hotkey, () => unregister++);
                }
            }
            Assert.All(calls.Values, count => Assert.Equal(normal ? 5 : 0, count));
            Assert.Equal(normal ? 5 : 0, prune);
            Assert.Equal(prune, census);
            Assert.Equal(prune, delete);
            Assert.Equal(normal ? 2 : 0, unregister);
        }

        [Theory]
        [InlineData("live")]
        [InlineData("rerun")]
        public void ConflictingSavedRestoreFailsWithoutRewritingSettingsOrObservingAppearance(string restore)
        {
            Directory.CreateDirectory(Own);
            SettingsStore store = new SettingsStore(Path.Combine(Own, "settings.json"));
            Assert.True(store.Save(new AppSettings { RestoreMode = restore }));
            byte[] before = File.ReadAllBytes(store.FilePath);
            Assert.Throws<ArgumentException>(() => Library());
            Assert.Equal(before, File.ReadAllBytes(store.FilePath));
            Assert.False(Directory.Exists(Path.Combine(Own, "config")));
        }

        [Fact]
        public void ConfigOutsideOwnRootIsRejectedAtLoadAndOnLaterAccessBeforeWriting()
        {
            AppSettings settings = new AppSettings { RestoreMode = CommandRestore.None };
            Assert.Equal(Path.Combine(Own, "config"), Isolated.ConfigDirectory(null));
            foreach (string config in new[] { Standard, Own + "-sibling", Path.Combine(Own, "..", "foreign"), "relative" })
            {
                settings.ConfigDirectory = config;
                Assert.Throws<ArgumentException>(() => Isolated.ValidateSettings(settings));
            }
            Directory.CreateDirectory(Own);
            SettingsStore store = new SettingsStore(Path.Combine(Own, "settings.json"));
            Assert.True(store.Save(settings));
            byte[] before = File.ReadAllBytes(store.FilePath);
            Assert.Throws<ArgumentException>(() => Library());
            Assert.Equal(before, File.ReadAllBytes(store.FilePath));
            Assert.False(Directory.Exists(Standard));
        }

        [Fact]
        public async Task ActualLibraryEndpointsStayInertAcrossSettingsChangesAndAdditionalLibraries()
        {
            Directory.CreateDirectory(Own);
            StartupMode mode = Isolated;
            foreach (int window in new[] { 1, 2 })
            {
                WindowLibrary library = new WindowLibrary(Own, () => throw new InvalidOperationException("No appearance reader"), mode);
                Assert.Same(mode, library.Integrations.Mode);
                library.StartLive();
                library.StartHotkey();
                library.ScheduleJumpList();
                library.Settings.NotificationsEnabled = true;
                library.Settings.ConfigDirectory = Path.Combine(Own, "nested", "config");
                library.Integrations.Mode.ValidateSettings(library.Settings);
                library.ScheduleJumpList();
                library.NotifyApp("test", "title", "body");
                library.ShowBanner("tag", "group", "title", "body", null, "must not run");
                Assert.Null(library.RegisterHotkey(null));
                Assert.Null(library.Live);
                Assert.Equal(CommandRestore.None, library.LaunchRestoreMode);
                Assert.Throws<InvalidOperationException>(() => library.Daemons);
                foreach (string command in new[] { "live.list", "live.prune", "live.tree", "live.attach", "live.reset", "live.kill", "live.screen" })
                {
                    Task<ControlResponse> task = (Task<ControlResponse>)typeof(WindowLibrary)
                        .GetMethod("HandleAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .Invoke(library, new object?[] { new ControlRequest { Cmd = command }, null })!;
                    ControlResponse response = await task;
                    Assert.False(response.Ok);
                    Assert.Contains("AGSHELL_ISOLATED", response.Error);
                }
                library.Settings.ConfigDirectory = Standard;
                Assert.Throws<ArgumentException>(() => library.ConfigFolder);
            }
            Assert.False(Directory.Exists(Standard));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ActualProductionEntryPointsUseInjectedRouterForStartupAndLaterCallbacks(bool isolated)
        {
            Directory.CreateDirectory(Own);
            StartupMode mode = isolated ? Isolated : StartupMode.Normal;
            List<SharedIntegration> calls = new List<SharedIntegration>();
            WindowLibrary library = new WindowLibrary(Own, () => throw new Exception("No appearance reader"), mode,
                (feature, native) => calls.Add(feature));
            library.StartLive();
            library.StartNotifications(null!);
            library.StartHotkey();
            foreach (string phase in new[] { "start", "settings", "model-event", "additional-window", "closing-event" })
            {
                library.ScheduleJumpList();
                library.Settings.NotificationsEnabled = true;
                library.NotifyApp(phase, "title", "body");
                library.RegisterHotkey(null);
            }
            Assert.Equal(isolated ? 0 : 1, calls.Count(feature => feature == SharedIntegration.Live));
            Assert.Equal(isolated ? 0 : 6, calls.Count(feature => feature == SharedIntegration.Notifications));
            Assert.Equal(isolated ? 0 : 6, calls.Count(feature => feature == SharedIntegration.Hotkey));
            Assert.Equal(isolated ? 0 : 5, calls.Count(feature => feature == SharedIntegration.JumpList));
            Assert.Null(library.Live);
        }

        [Theory]
        [InlineData(null, "1")]
        [InlineData("1", "")]
        [InlineData("1", "0")]
        [InlineData("1", "true")]
        public void IsolatedLiveRequiresBothExplicitFlags(string? isolated, string live)
        {
            Assert.Throws<ArgumentException>(() => StartupMode.Parse(isolated, Own, Standard, live));
            Assert.False(Directory.Exists(root));
        }

        [Fact]
        public void IsolatedLiveRoutesOnlyLiveAndKeepsCopiesUnderOwnState()
        {
            StartupMode mode = StartupMode.Parse("1", Own, Standard, "1");
            List<SharedIntegration> calls = new List<SharedIntegration>();
            WindowLibrary library = new WindowLibrary(Own, () => throw new Exception("No appearance reader"), mode,
                (feature, native) => calls.Add(feature));
            library.Settings.RestoreMode = CommandRestore.Live;
            mode.ValidateSettings(library.Settings);
            library.StartLive();
            library.StartHotkey();
            library.StartNotifications(null!);
            library.ScheduleJumpList();
            Assert.Equal(new[] { SharedIntegration.Live }, calls);
            Assert.True(mode.LiveEnabled);
            Assert.True(mode.Isolated);
            Assert.Equal(Path.Combine(Own, "live-builds"), library.DaemonCopy.Root);
            Assert.Equal(Path.Combine(Own, "config"), library.ConfigFolder);
            Assert.Equal(Path.Combine(Own, "WebView2"), library.WebViewDataFolder);
            Assert.NotNull(library.Daemons);
            Assert.Throws<ArgumentException>(() => mode.ValidateSettings(new AppSettings { RestoreMode = "rerun" }));
            Assert.Throws<ArgumentException>(() => mode.ValidateSettings(new AppSettings { RestoreMode = "live", ConfigDirectory = Standard }));
            Assert.False(Directory.Exists(Standard));
        }

        [Fact]
        public void IsolatedCopyPruneLeavesOtherRootsUntouched()
        {
            StartupMode mode = StartupMode.Parse("1", Own, Standard, "1");
            LiveDaemonCopy copy = new LiveDaemonCopy(mode);
            string old = Path.Combine(copy.Root, "old-build");
            string current = Path.Combine(copy.Root, LiveDaemonCopy.Build);
            Directory.CreateDirectory(old);
            Directory.CreateDirectory(current);
            Directory.CreateDirectory(Standard);
            string foreign = Path.Combine(Standard, "keep.txt");
            File.WriteAllText(foreign, "foreign");
            File.WriteAllText(Path.Combine(old, "old.txt"), "own old");
            File.WriteAllText(Path.Combine(current, "keep.txt"), "own current");
            copy.Prune();
            Assert.False(Directory.Exists(old));
            Assert.Equal("own current", File.ReadAllText(Path.Combine(current, "keep.txt")));
            Assert.Equal("foreign", File.ReadAllText(foreign));
        }

        private WindowLibrary Library() => new WindowLibrary(Own,
            () => throw new InvalidOperationException("Headless isolation tests must not observe Windows appearance"), Isolated);

        [Fact]
        public void ProductionCallSitesGuardNativeAndDeferredPathsBeforeTheirFirstSideEffect()
        {
            string Source(string name)
            {
                string path = AppContext.BaseDirectory;
                while (!File.Exists(Path.Combine(path, "agshell.slnx"))) path = Path.GetDirectoryName(path)!;
                return File.ReadAllText(Path.Combine(path, "src", "AgShell.App", name));
            }
            string program = Source("Program.cs");
            Assert.True(program.IndexOf("mode = StartupMode.Parse", StringComparison.Ordinal) < program.IndexOf("StateDirectoryLock.Acquire", StringComparison.Ordinal));
            Assert.True(program.IndexOf("mode = StartupMode.Parse", StringComparison.Ordinal) < program.IndexOf("if (!WaitForRelaunch", StringComparison.Ordinal));
            Assert.Contains("if (mode.Isolated)", program);
            string library = Source("WindowLibrary.cs");
            Assert.True(library.IndexOf("Integrations.Mode.ValidateSettings(Settings)", StringComparison.Ordinal) < library.IndexOf("MoveConfigFromStateDirectory();", StringComparison.Ordinal));
            Assert.Contains("Integrations.Run(SharedIntegration.Live, StartLiveCore)", library);
            Assert.Contains("Integrations.Run(SharedIntegration.Hotkey, StartHotkeyCore)", library);
            Assert.Contains("Integrations.Run<string>(SharedIntegration.Hotkey", library);
            Assert.Contains("library.StartNotifications(application);", library);
            Assert.Contains("Integrations.Run(SharedIntegration.Notifications, () => ShowBannerCore", library);
            Assert.Contains("Integrations.RequireLive();", library);
            Assert.Contains("Integrations.Run(SharedIntegration.JumpList, QueueJumpList)", Source("WindowLibrary.JumpList.cs"));
            Assert.Contains("Integrations.Run(SharedIntegration.JumpList, RefreshJumpList)", Source("WindowLibrary.JumpList.cs"));
            Assert.Contains("Library.Integrations.Run(SharedIntegration.Notifications, () => ClearDeliveredBannersCore", Source("MainWindow.xaml.cs"));
            Assert.DoesNotContain("ToastNotificationManagerCompat.Uninstall", library);
        }
    }
}
