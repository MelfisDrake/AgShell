using System.IO;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App
{
    internal sealed class StartupMode
    {
        public const string EnvironmentVariable = "AGSHELL_ISOLATED";
        public const string LiveEnvironmentVariable = "AGSHELL_ISOLATED_LIVE";
        public static StartupMode Normal { get; } = new StartupMode(null);

        private StartupMode(string? stateDirectory, bool isolatedLive = false)
        {
            StateDirectory = stateDirectory;
            IsolatedLive = isolatedLive;
        }

        public string? StateDirectory { get; }
        public bool Isolated => StateDirectory is not null;
        public bool IsolatedLive { get; }
        public bool LiveEnabled => !Isolated || IsolatedLive;

        public static StartupMode Parse(string? flag, string? explicitStateDirectory, string standardDirectory, string? liveFlag = null)
        {
            if (liveFlag is not null && (liveFlag != "1" || flag != "1"))
                throw new ArgumentException("AGSHELL_ISOLATED_LIVE requires exactly 1 and AGSHELL_ISOLATED=1.");
            if (flag is null) return Normal;
            if (flag != "1") throw new ArgumentException("AGSHELL_ISOLATED must be exactly 1, or unset for normal startup.");
            string root = Canonical(explicitStateDirectory);
            foreach (string normal in new[] { standardDirectory, DebugStateDirectory.Sibling(standardDirectory) })
            {
                string known = Canonical(normal);
                if (Within(root, known) || Within(known, root))
                    throw new ArgumentException("AGSHELL_ISOLATED requires AGSHELL_STATE_DIR separate from normal agshell and agshell-debug roots.");
            }

            return new StartupMode(root, liveFlag == "1");
        }

        public void ValidateBinding(string dataDirectory)
        {
            if (Isolated && !string.Equals(Canonical(dataDirectory), StateDirectory, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The isolated state directory cannot change during this process.");
        }

        public void ValidateSettings(AppSettings settings)
        {
            if (!Isolated) return;
            if (settings.EffectiveRestoreMode != CommandRestore.None && !(IsolatedLive && settings.EffectiveRestoreMode == CommandRestore.Live))
                throw new ArgumentException("AGSHELL_ISOLATED requires restoreMode=none, or live with AGSHELL_ISOLATED_LIVE=1; rerun is unavailable.");
            ConfigDirectory(settings.ConfigDirectory);
        }

        public string ConfigDirectory(string? setting)
        {
            string folder = Canonical(string.IsNullOrEmpty(setting) ? Path.Combine(StateDirectory!, "config") : setting);
            if (!Within(folder, StateDirectory!))
                throw new ArgumentException("AGSHELL_ISOLATED requires configDirectory inside its own AGSHELL_STATE_DIR.");
            return folder;
        }

        private static string Canonical(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                throw new ArgumentException("AGSHELL_ISOLATED requires an explicit absolute AGSHELL_STATE_DIR and absolute config paths.");
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (full == Path.GetPathRoot(full)) throw new ArgumentException("An isolated directory cannot be a filesystem root.");
            return full;
        }

        private static bool Within(string path, string root)
        {
            return string.Equals(path, root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal enum SharedIntegration
    {
        Live,
        JumpList,
        Notifications,
        Hotkey,
    }

    internal sealed class StartupIntegrations
    {
        private readonly Action<SharedIntegration, Action> invoke;

        public StartupIntegrations(StartupMode mode, Action<SharedIntegration, Action>? invoke = null)
        {
            Mode = mode;
            this.invoke = invoke ?? ((_, action) => action());
        }

        public StartupMode Mode { get; }

        public void Run(SharedIntegration integration, Action action)
        {
            if (!Mode.Isolated || (integration == SharedIntegration.Live && Mode.IsolatedLive)) invoke(integration, action);
        }

        public T? Run<T>(SharedIntegration integration, Func<T?> action)
        {
            T? result = default;
            Run(integration, () => { result = action(); });
            return result;
        }

        public void RequireLive()
        {
            if (!Mode.LiveEnabled) throw new InvalidOperationException("Live integration is unavailable with AGSHELL_ISOLATED=1.");
        }
    }
}
