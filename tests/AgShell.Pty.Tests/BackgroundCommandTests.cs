using System.Diagnostics;
using System.Text;

namespace AgShell.Pty.Tests
{
    public class BackgroundCommandTests
    {
        [Fact]
        public async Task InputIsUtf8AndOutputDoesNotNeedAReader()
        {
            string output = Path.Combine(Path.GetTempPath(), "agshell-hook-" + Guid.NewGuid().ToString("N"));
            try
            {
                ProcessStartInfo start = Shell("more > \"" + output + "\" & echo discarded & echo discarded 1>&2");
                start.Environment["AGSHELL_HOOK_TEST"] = "keep";
                using BackgroundCommand command = BackgroundCommand.Start(start, true);
                await command.WriteInputAsync(Encoding.UTF8.GetBytes("{\"name\":\"проверка\"}\n"), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal(0, await command.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.Contains("проверка", File.ReadAllText(output, Encoding.UTF8));
            }
            finally
            {
                File.Delete(output);
            }
        }

        [Fact]
        public async Task ExitAndCancellationDoNotWaitForDescendantHoldingInput()
        {
            string pidFile = Path.Combine(Path.GetTempPath(), "agshell-hook-pid-" + Guid.NewGuid().ToString("N"));
            Process? descendant = null;
            Process? parent = null;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AgShell.Pty.Tests.exe"),
                    "input-parent \"" + pidFile + "\"")
                {
                    WorkingDirectory = Path.GetTempPath(),
                };
                using BackgroundCommand command = BackgroundCommand.Start(start, true);
                parent = Process.GetProcessById(command.Id);
                using CancellationTokenSource cancel = new CancellationTokenSource();
                Task writing = command.WriteInputAsync(new byte[4 * 1024 * 1024], cancel.Token);
                Assert.Equal(0, await command.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)));
                descendant = Process.GetProcessById(int.Parse(File.ReadAllText(pidFile).Trim()));
                Assert.False(writing.IsCompleted);
                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writing.WaitAsync(TimeSpan.FromSeconds(5)));
            }
            finally
            {
                if (parent is not null)
                {
                    if (!parent.HasExited) parent.Kill(entireProcessTree: true);
                    parent.Dispose();
                }

                if (descendant is not null)
                {
                    if (!descendant.HasExited) descendant.Kill();
                    descendant.Dispose();
                }
                else if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out int pid))
                {
                    using Process child = Process.GetProcessById(pid);
                    if (!child.HasExited) child.Kill();
                }

                File.Delete(pidFile);
            }
        }

        [Fact]
        public async Task StderrWriterSurvivesSnapshotRemovalAndParentExit()
        {
            string root = Path.Combine(Path.GetTempPath(), "agshell-stderr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            AgShell.Protocol.CommandStderrFile capture = AgShell.Protocol.CommandStderrFile.TryCreate()!;
            Process? parent = null;
            Process? descendant = null;
            try
            {
                string done = Path.Combine(root, "done");
                ProcessStartInfo start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AgShell.Pty.Tests.exe"),
                    "stderr-parent \"" + root + "\"") { WorkingDirectory = root };
                using BackgroundCommand command = BackgroundCommand.Start(start, false, capture.Path);
                try { parent = Process.GetProcessById(command.Id); }
                catch (ArgumentException) { }
                Assert.Null(command.ErrorCaptureFailure);
                Assert.Equal(0, await command.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)));
                descendant = StderrDescendant(root);
                Assert.NotNull(descendant);
                Assert.False(descendant.HasExited);
                string tail = Encoding.UTF8.GetString(capture.Consume(16384));
                Assert.Contains("early", tail);
                Assert.DoesNotContain("late", tail);
                Assert.False(File.Exists(capture.Path));
                File.WriteAllText(Path.Combine(root, "release"), string.Empty);
                await descendant.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(0, descendant.ExitCode);
                Assert.Equal("done", File.ReadAllText(done));
                Assert.False(File.Exists(capture.Path));
            }
            finally
            {
                if (parent is not null)
                {
                    if (!parent.HasExited)
                    {
                        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "AgShell.Pty.Tests.exe"), parent.MainModule?.FileName, ignoreCase: true);
                        parent.Kill();
                    }

                    await parent.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                    parent.Dispose();
                }

                descendant ??= StderrDescendant(root);
                if (descendant is not null)
                {
                    if (!descendant.HasExited) descendant.Kill();
                    await descendant.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                    descendant.Dispose();
                }

                capture.Dispose();
                Directory.Delete(root, true);
            }
        }

        private static Process? StderrDescendant(string root)
        {
            string identity = Path.Combine(root, "child-process");
            if (!File.Exists(identity)) return null;
            string[] fields = File.ReadAllLines(identity);
            if (fields.Length != 2 || !int.TryParse(fields[0], out int pid) || !long.TryParse(fields[1], out long started)) return null;
            Process child;
            try { child = Process.GetProcessById(pid); }
            catch (ArgumentException) { return null; }
            try
            {
                if (!child.HasExited && child.StartTime.ToUniversalTime().Ticks == started &&
                    string.Equals(child.MainModule?.FileName, Path.Combine(AppContext.BaseDirectory, "AgShell.Pty.Tests.exe"), StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }
            catch (InvalidOperationException) { }

            child.Dispose();
            return null;
        }

        [Fact]
        public async Task UnavailableStderrFileFallsBackToNull()
        {
            using BackgroundCommand command = BackgroundCommand.Start(Shell("echo discarded 1>&2"), false,
                Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.err"));
            Assert.NotNull(command.ErrorCaptureFailure);
            Assert.Equal(0, await command.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        }

        private static ProcessStartInfo Shell(string line)
        {
            return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"), "/d /s /c \"" + line + "\"")
            {
                WorkingDirectory = Path.GetTempPath(),
            };
        }
    }
}
