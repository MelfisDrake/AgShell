using System.IO;
using System.Text.Json;
using AgShell.App;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App.Tests
{
    public sealed class StateLoadDiagnosticsTests : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "agshell-load-diagnostics-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        [InlineData(false, false, true)]
        [InlineData(true, true, true)]
        public void InventoryExplainsInvalidStateAndBackupFailureWithoutExposingValues(bool launch, bool stray, bool blockBackup)
        {
            string path = Prepare(stray);
            string source = "{\"version\":1,\"workspaces\":[{\"id\":\"secret-session-id\",\"name\":\"private workspace\"}]}";
            File.WriteAllText(path, source);
            byte[] before = File.ReadAllBytes(path);
            WindowLibrary library = Library();
            List<string> messages = new List<string>();
            using (FileStream? locked = blockBackup ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
            {
                AssertIncomplete(library.PaneClaims(launch, (_, message) => messages.Add(message)));
            }

            string diagnostic = Assert.Single(messages);
            Assert.Contains(path, diagnostic);
            Assert.Contains("invalid state JSON", diagnostic);
            Assert.DoesNotContain("secret-session-id", diagnostic);
            Assert.DoesNotContain("private workspace", diagnostic);
            if (blockBackup)
            {
                Assert.Contains("backup failed:", diagnostic);
                Assert.Equal(before, File.ReadAllBytes(path));
                messages.Clear();
                AssertIncomplete(library.PaneClaims(launch, (_, message) => messages.Add(message)));
                Assert.DoesNotContain("backup failed:", Assert.Single(messages));
            }

            string backup = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt-*"));
            Assert.Equal(before, File.ReadAllBytes(backup));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LockedReadKeepsBytesAndRetryReturnsTheSameClaims(bool launch)
        {
            string path = Prepare(false);
            string pane = Guid.NewGuid().ToString();
            StateStore store = new StateStore(path);
            store.Save(new StateSnapshot
            {
                Workspaces = new List<WorkspaceSnapshot> { new WorkspaceSnapshot { Id = Guid.NewGuid(), Sessions = new List<SessionSnapshot>
                {
                    new SessionSnapshot { Id = Guid.NewGuid(), PaneIds = new Dictionary<string, string> { ["left"] = pane } },
                } } },
            });
            byte[] before = File.ReadAllBytes(path);
            WindowLibrary library = Library();
            List<string> messages = new List<string>();
            using (FileStream locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                AssertIncomplete(library.PaneClaims(launch, (_, message) => messages.Add(message)));
            }

            string diagnostic = Assert.Single(messages);
            Assert.Contains(path, diagnostic);
            Assert.Contains("read failed: IOException", diagnostic);
            Assert.Equal(before, File.ReadAllBytes(path));
            messages.Clear();
            (List<LiveInventory.Claim> claims, bool complete) = library.PaneClaims(launch, (_, message) => messages.Add(message));
            Assert.True(complete);
            Assert.Equal(pane, Assert.Single(claims).PaneId);
            Assert.Empty(messages);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt-*"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void InventoryExplainsVersionMismatch(bool launch)
        {
            string path = Prepare(false);
            File.WriteAllText(path, "{\"version\":99,\"workspaces\":[]}");
            byte[] before = File.ReadAllBytes(path);
            List<string> messages = new List<string>();
            AssertIncomplete(Library().PaneClaims(launch, (_, message) => messages.Add(message)));
            string diagnostic = Assert.Single(messages);
            Assert.Contains(path, diagnostic);
            Assert.Contains("unsupported state version 99 (expected 1)", diagnostic);
            Assert.Equal(before, File.ReadAllBytes(Assert.Single(Directory.GetFiles(directory, "*.version-99-*"))));
        }

        [Fact]
        public void AccessDeniedHasItsOwnReasonAndKeepsInventoryIncomplete()
        {
            string path = Prepare(false);
            Directory.CreateDirectory(path);
            List<string> messages = new List<string>();
            AssertIncomplete(Library().PaneClaims(false, (_, message) => messages.Add(message)));
            string diagnostic = Assert.Single(messages);
            Assert.Contains(path, diagnostic);
            Assert.Contains("read failed: UnauthorizedAccessException", diagnostic);
            Assert.True(Directory.Exists(path));
        }

        private string Prepare(bool stray)
        {
            Directory.CreateDirectory(directory);
            Guid id = Guid.NewGuid();
            string stateFile = stray ? Path.Combine("windows", id + ".json") : "state.json";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(directory, stateFile))!);
            File.WriteAllText(Path.Combine(directory, "windows.json"), JsonSerializer.Serialize(new
            {
                version = 1,
                windows = new[] { new { id, name = "fixture", open = false, stateFile = "state.json" } },
            }));
            if (stray) new StateStore(Path.Combine(directory, "state.json")).Save(new StateSnapshot());
            return Path.Combine(directory, stateFile);
        }

        private WindowLibrary Library() => new WindowLibrary(directory, () => throw new InvalidOperationException("No GUI in this fixture"));

        private static void AssertIncomplete((List<LiveInventory.Claim> Claims, bool Complete) walk)
        {
            Assert.False(walk.Complete);
            (List<ControlLiveEntry> rows, bool complete) = LiveInventory.Join(
                new[] { new LiveInventory.Daemon(Guid.NewGuid().ToString(), 0, 123, null) }, walk.Claims, walk.Complete, _ => false);
            Assert.False(complete);
            Assert.Equal(LiveInventory.Unknown, Assert.Single(rows).State);
            Assert.Null(LiveInventory.NamesToPrune(rows, complete));
        }
    }
}
