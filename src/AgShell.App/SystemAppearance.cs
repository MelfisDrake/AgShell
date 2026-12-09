using System.Windows;
using AgShell.Core;
using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace AgShell.App
{
    /// <summary>
    /// agterm's SystemAppearanceObserver: one watcher for the whole app, started once, that tells the open windows when the
    /// Windows mode, Transparency effects or the accent color change; a window listens while it is open.
    /// </summary>
    public sealed class SystemAppearance : IDisposable
    {
        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private readonly UISettings? uiSettings;
        private readonly Func<SystemAppearanceSnapshot> readSnapshot;
        private readonly Func<string> readAccent;
        private readonly Action<Action> dispatch;
        private SystemAppearanceSnapshot snapshot;
        private int disposed;
        private int refreshQueued;

        public SystemAppearance() : this(new UISettings())
        {
        }

        private SystemAppearance(UISettings settings) : this(ReadSnapshot, () => ReadAccent(settings),
            action => Application.Current?.Dispatcher.BeginInvoke(action))
        {
            uiSettings = settings;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            uiSettings.ColorValuesChanged += OnColorValuesChanged;
        }

        internal SystemAppearance(Func<SystemAppearanceSnapshot> readSnapshot, Func<string> readAccent, Action<Action> dispatch)
        {
            this.readSnapshot = readSnapshot;
            this.readAccent = readAccent;
            this.dispatch = dispatch;
            snapshot = readSnapshot();
            Accent = readAccent();
        }

        public SystemAppearanceSnapshot Snapshot => Volatile.Read(ref snapshot);

        /// <summary>Whether apps show dark, as agterm takes NSApp's effective appearance.</summary>
        public bool Dark => Snapshot.Dark;

        /// <summary>agterm's Reduce Transparency the other way round: Transparency effects on in the Windows settings.</summary>
        public bool Transparency => Snapshot.Transparency;
        public bool HighContrast => Snapshot.HighContrast;

        /// <summary>agterm's Color.accentColor with no accent of its own in the assets: the accent color Windows is set to.</summary>
        public string Accent { get; private set; }

        /// <summary>The mode or Transparency effects changed: the windows resolve their theme and backdrop again.</summary>
        public event Action? AppearanceChanged;

        /// <summary>A new accent repaints the selections, as AppKit redraws accentColor in agterm.</summary>
        public event Action? AccentChanged;

        private static bool ReadDark()
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return Themes.AppsDark(key?.GetValue("AppsUseLightTheme"));
        }

        private static bool ReadTransparency()
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("EnableTransparency") is not int enabled || enabled != 0;
        }

        private static string ReadAccent(UISettings settings)
        {
            global::Windows.UI.Color accent = settings.GetColorValue(UIColorType.Accent);
            return $"#{accent.R:x2}{accent.G:x2}{accent.B:x2}";
        }

        private static SystemAppearanceSnapshot ReadSnapshot()
        {
            SystemPalette? palette = SystemParameters.HighContrast ? new SystemPalette(
                Hex(SystemColors.WindowColor), Hex(SystemColors.WindowTextColor), Hex(SystemColors.HighlightColor),
                Hex(SystemColors.HighlightTextColor), Hex(SystemColors.GrayTextColor)) : null;
            return new SystemAppearanceSnapshot(ReadDark(), ReadTransparency(), palette);
        }

        private static string Hex(System.Windows.Media.Color color) => $"#{color.R:x2}{color.G:x2}{color.B:x2}";

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Refresh();
        private void OnColorValuesChanged(UISettings sender, object args) => Refresh();

        internal void Refresh()
        {
            if (Volatile.Read(ref disposed) != 0 || Interlocked.Exchange(ref refreshQueued, 1) != 0) return;
            dispatch(() =>
            {
                Interlocked.Exchange(ref refreshQueued, 0);
                if (Volatile.Read(ref disposed) != 0) return;
                SystemAppearanceSnapshot next = readSnapshot();
                bool changed = next != Snapshot;
                Volatile.Write(ref snapshot, next);
                if (changed) AppearanceChanged?.Invoke();
                string accent = readAccent();
                if (accent == Accent) return;
                Accent = accent;
                AccentChanged?.Invoke();
            });
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            if (uiSettings is null) return;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            uiSettings.ColorValuesChanged -= OnColorValuesChanged;
        }
    }
}
