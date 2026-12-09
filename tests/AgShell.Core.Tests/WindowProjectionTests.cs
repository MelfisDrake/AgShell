using AgShell.App;
using AgShell.Protocol;
using System.Text.Json;

namespace AgShell.Core.Tests
{
    public class WindowProjectionTests
    {
        private sealed class Entry : IProjectionEntry
        {
            public Guid Id { get; init; } = Guid.NewGuid();
        }

        private sealed class Owner : IProjectionOwner<Entry>
        {
            public required Entry ProjectionEntry { get; init; }
            public bool ProjectionAccess { get; set; } = true;
            public IntPtr ProjectionHandle { get; set; } = new IntPtr(-1);
            public AppModel ProjectionModel { get; } = new AppModel();
            public ProjectionFlags Flags { get; set; }
            public bool Throw { get; set; }
            public int FlagReads { get; private set; }
            public ProjectionFlags ReadProjectionFlags()
            {
                ++FlagReads;
                if (Throw) throw new InvalidOperationException("sample");
                return Flags;
            }
        }

        private static ControlRequest Request(Entry entry, ControlArgs? args = null)
        {
            return new ControlRequest { Cmd = "window.projection", Target = entry.Id.Wire(), Args = args };
        }

        [Fact]
        public void SamplesCurrentModelAcrossWorkspacesAndDetachesEveryScalar()
        {
            Entry entry = new Entry();
            Owner owner = new Owner { ProjectionEntry = entry };
            Owner other = new Owner { ProjectionEntry = new Entry() };
            other.ProjectionModel.AddWorkspace("foreign");
            List<Entry> entries = new List<Entry> { entry };
            List<Owner> owners = new List<Owner> { owner, other };
            int changed = 0;
            owner.ProjectionModel.Changed += () => ++changed;
            owner.ProjectionModel.Events.Appended += _ => ++changed;
            ControlWindowProjection first = WindowProjection.Read(Request(entry), entries, owners).Result!.WindowProjection!;
            Assert.Equal(0, changed);
            Assert.Equal(0, first.WorkspaceCount);
            Assert.Equal(0, first.SessionCount);
            Assert.Equal("0xFFFFFFFFFFFFFFFF", first.OwnerHwnd);
            Workspace one = owner.ProjectionModel.AddWorkspace("one");
            owner.ProjectionModel.AddSession(one.Id, "pwsh", "C:\\", select: false);
            ControlWindowProjection second = WindowProjection.Read(Request(entry), entries, owners).Result!.WindowProjection!;
            Assert.Equal(1, second.WorkspaceCount);
            Assert.Equal(1, second.SessionCount);
            Workspace two = owner.ProjectionModel.AddWorkspace("two");
            owner.ProjectionModel.AddSession(two.Id, "cmd", "C:\\", select: false);
            entries.Add(new Entry());
            owner.Flags = new ProjectionFlags(true, false, true);
            ControlWindowProjection third = WindowProjection.Read(Request(entry), entries, owners).Result!.WindowProjection!;
            Assert.Equal(2, third.WorkspaceCount);
            Assert.Equal(2, third.SessionCount);
            Assert.Equal(2, third.RegistryRowCount);
            Assert.True(third.Zoomed);
            Assert.True(third.Fullscreen);
            Assert.False(first.Zoomed);
            Assert.Equal(1, first.RegistryRowCount);
            Assert.Equal(0, first.WorkspaceCount);
            Assert.Equal(3, owner.FlagReads);
            owner.Flags = new ProjectionFlags(false, true, false);
            Assert.True(WindowProjection.Read(Request(entry), entries, owners).Result!.WindowProjection!.Minimized);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("active")]
        [InlineData("00000000")]
        [InlineData("{00000000-0000-0000-0000-000000000000}")]
        [InlineData(" 00000000-0000-0000-0000-000000000000 ")]
        public void RequiresFullTarget(string? target)
        {
            ControlResponse response = WindowProjection.Read(new ControlRequest { Cmd = "window.projection", Target = target }, new List<Entry>(), new List<Owner>());
            Assert.False(response.Ok);
            Assert.Equal("window.projection requires a full window ID", response.Error);
        }

        [Fact]
        public void ExactEntryBindingAndAllRowsAreRequired()
        {
            Entry entry = new Entry();
            Owner owner = new Owner { ProjectionEntry = entry };
            List<Entry> entries = new List<Entry>();
            List<Owner> owners = new List<Owner> { owner };
            Assert.StartsWith("no such window:", WindowProjection.Read(Request(entry), entries, owners).Error);
            entries.Add(entry);
            owners.Clear();
            owners.Add(new Owner { ProjectionEntry = new Entry { Id = entry.Id } });
            Assert.Equal("window not open", WindowProjection.Read(Request(entry), entries, owners).Error);
            owners.Clear();
            Assert.Equal("window not open", WindowProjection.Read(Request(entry), entries, owners).Error);
            owners.Add(owner);
            owners.Add(owner);
            Assert.Equal("window.projection has an ambiguous owner", WindowProjection.Read(Request(entry), entries, owners).Error);
            owners.RemoveAt(1);
            entries.Add(entry);
            Assert.Equal("window.projection has an ambiguous window ID", WindowProjection.Read(Request(entry), entries, owners).Error);
            entries.RemoveAt(1);
            owner.ProjectionAccess = false;
            Assert.Equal("window.projection requires the owner dispatcher", WindowProjection.Read(Request(entry), entries, owners).Error);
            owner.ProjectionAccess = true;
            owner.ProjectionHandle = IntPtr.Zero;
            Assert.Equal("window.projection owner HWND is unavailable", WindowProjection.Read(Request(entry), entries, owners).Error);
            owner.ProjectionHandle = new IntPtr(1);
            owner.Throw = true;
            Assert.Equal("window.projection sample failed", WindowProjection.Read(Request(entry), entries, owners).Error);
        }

        [Fact]
        public void ScopeAndCaseAreExplicit()
        {
            Entry entry = new Entry();
            Owner owner = new Owner { ProjectionEntry = entry };
            List<Entry> entries = new List<Entry> { entry };
            List<Owner> owners = new List<Owner> { owner };
            Assert.True(WindowProjection.Read(Request(entry) with { Target = entry.Id.Wire().ToLowerInvariant() }, entries, owners).Ok);
            Assert.True(WindowProjection.Read(Request(entry, new ControlArgs { Window = entry.Id.Wire() }), entries, owners).Ok);
            foreach (string scope in new[] { "", "active", entry.Id.Wire()[..8], Guid.NewGuid().Wire(), " " + entry.Id.Wire() + " " })
                Assert.Equal("window.projection has a conflicting window scope", WindowProjection.Read(Request(entry, new ControlArgs { Window = scope }), entries, owners).Error);
            Assert.Equal("window.projection does not support other arguments", WindowProjection.Read(Request(entry, new ControlArgs { Workspace = "active" }), entries, owners).Error);
        }

        [Fact]
        public void CheckedSumRejectsOverflowWithoutSerializingCounts()
        {
            Entry entry = new Entry();
            Owner owner = new Owner { ProjectionEntry = entry };
            Workspace one = owner.ProjectionModel.AddWorkspace("one");
            Workspace two = owner.ProjectionModel.AddWorkspace("two");
            owner.ProjectionModel.AddSession(two.Id, "cmd", "C:\\", select: false);
            List<Session> sessions = Assert.IsType<List<Session>>(one.Sessions);
            System.Reflection.FieldInfo size = typeof(List<Session>).GetField("_size", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Assert.NotNull(size);
            ControlResponse response;
            try
            {
                size.SetValue(sessions, int.MaxValue);
                response = WindowProjection.Read(Request(entry), new List<Entry> { entry }, new List<Owner> { owner });
            }
            finally
            {
                size.SetValue(sessions, 0);
            }
            Assert.False(response.Ok);
            Assert.Null(response.Result);
            Assert.Equal("window.projection count overflow", response.Error);
            Assert.Equal(0, owner.FlagReads);
        }

        [Fact]
        public void SerializationIncludesAllZeroAndFalseValues()
        {
            Entry entry = new Entry();
            ControlResponse response = WindowProjection.Read(Request(entry), new List<Entry> { entry }, new List<Owner> { new Owner { ProjectionEntry = entry } });
            using JsonDocument json = JsonDocument.Parse(ControlJson.Serialize(response));
            JsonElement dto = json.RootElement.GetProperty("result").GetProperty("windowProjection");
            Assert.Equal(10, dto.EnumerateObject().Count());
            Assert.Equal(0, dto.GetProperty("workspaceCount").GetInt32());
            Assert.Equal(0, dto.GetProperty("sessionCount").GetInt32());
            Assert.False(dto.GetProperty("zoomed").GetBoolean());
            Assert.False(dto.GetProperty("minimized").GetBoolean());
            Assert.False(dto.GetProperty("fullscreen").GetBoolean());
            Assert.True(dto.GetProperty("open").GetBoolean());
        }
    }
}
