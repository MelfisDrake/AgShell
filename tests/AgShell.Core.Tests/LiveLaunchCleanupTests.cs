using AgShell.Protocol;

namespace AgShell.Core.Tests
{
    public sealed class LiveLaunchCleanupTests : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "agshell-launch-" + Guid.NewGuid().ToString("N"));
        private readonly string claimed = Guid.NewGuid().Wire();
        private readonly string orphan = Guid.NewGuid().Wire();

        [Theory]
        [InlineData("{broken", false, false)]
        [InlineData("null", false, false)]
        [InlineData("{\"restoreMode\":\"future\"}", false, false)]
        [InlineData("{\"restoreMode\":\"Live\"}", false, false)]
        [InlineData("{\"restoreMode\":12}", false, false)]
        [InlineData("{\"restoreMode\":{}}", false, false)]
        [InlineData("{\"restoreMode\":[]}", false, false)]
        [InlineData("{\"restoreMode\":\"none\"}", true, false)]
        [InlineData("{\"restoreMode\":\"rerun\"}", true, false)]
        [InlineData("{\"restoreMode\":\"live\"}", true, true)]
        [InlineData("{\"restoreMode\":null}", true, false)]
        [InlineData("{}", true, false)]
        [InlineData(null, true, false)]
        public void ActualLoaderGatesResetAndReapWithoutLosingSourceOrClaims(string? json, bool known, bool live)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "settings.json");
            if (json is not null)
            {
                File.WriteAllText(path, json);
            }

            SettingsStore store = new SettingsStore(path);
            AppSettings settings = store.Load();
            Assert.Equal(known, store.RestoreModeKnown);
            Assert.False(store.WriteBlocked);
            HashSet<string> claims = new HashSet<string> { claimed };
            string marker = Path.Combine(directory, "live-reset.json");
            File.WriteAllText(marker, "pending reset");
            int reset = 0;
            int listed = 0;
            List<string> killed = new List<string>();
            bool ran = LiveLaunchCleanup.Run(store.RestoreModeKnown, () => { reset++; File.Delete(marker); }, () =>
            {
                listed++;
                killed.AddRange(LiveReap.NamesToKill(new[]
                {
                    new LiveReap.Listed(claimed, 0), new LiveReap.Listed(orphan, 0),
                    new LiveReap.Listed(Guid.NewGuid().Wire(), 1), new LiveReap.Listed("other", 0),
                }, settings.EffectiveRestoreMode == CommandRestore.Live, claims)!);
            });

            Assert.Equal(known, ran);
            Assert.Equal(known ? 1 : 0, reset);
            Assert.Equal(known ? 1 : 0, listed);
            Assert.Equal(!known, File.Exists(marker));
            if (!known)
            {
                Assert.Equal("pending reset", File.ReadAllText(marker));
            }
            Assert.Equal(!known ? Array.Empty<string>() : live ? new[] { orphan } : new[] { claimed, orphan }, killed);
            Assert.Equal(new[] { claimed }, claims);
            if (json is not null)
            {
                string source = File.Exists(path) ? path : Assert.Single(Directory.GetFiles(directory, "settings.json.corrupt-*"));
                Assert.Equal(json, File.ReadAllText(source));
                Assert.True(store.Save(settings));
                if (source != path)
                {
                    Assert.Equal(json, File.ReadAllText(source));
                }
            }

            Assert.Equal(known, store.RestoreModeKnown);
        }

        [Fact]
        public void ReadFailureBlocksCleanupAndWritesButSuccessfulReloadRestoresNormalPolicy()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "settings.json");
            const string original = "{\"restoreMode\":\"live\"}";
            File.WriteAllText(path, original);
            SettingsStore store = new SettingsStore(path);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                store.Load();
                Assert.False(store.RestoreModeKnown);
                Assert.True(store.WriteBlocked);
                Assert.False(store.Save(new AppSettings()));
                Assert.False(LiveLaunchCleanup.Run(store.RestoreModeKnown, () => Assert.Fail("reset"), () => Assert.Fail("reap")));
            }

            Assert.Equal(original, File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(directory, "*.corrupt-*"));
            Assert.Equal(CommandRestore.Live, store.Load().EffectiveRestoreMode);
            Assert.True(store.RestoreModeKnown);
            Assert.False(store.WriteBlocked);
        }

        public void Dispose()
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
