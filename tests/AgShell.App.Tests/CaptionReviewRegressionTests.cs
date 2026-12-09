using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using AgShell.Core;

namespace AgShell.App.Tests
{
    public class CaptionReviewRegressionTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        [Fact]
        public void NativeKeysKeepPhysicalCodeRepeatAndReleaseAcrossFocusAndModalChanges()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            bool focused = true;
            bool allowed = true;
            bool Route(int message, int key, int scan, bool ctrl = false, bool repeat = false) => adapter.Route(message, key,
                ((long)scan << 16) | (repeat ? 1L << 30 : 0), focused, allowed, ctrl, false, false, false, events.Add);
            Assert.True(Route(0x100, 0x7a, 0x57));
            Assert.True(Route(0x100, 0x7a, 0x57, repeat: true));
            focused = false;
            allowed = false;
            Assert.True(Route(0x101, 0x7a, 0x57));
            Assert.False(adapter.Owns(0x7a));
            Assert.False(Route(0x100, 0xbc, 0x33, ctrl: true));
            focused = allowed = true;
            Assert.True(Route(0x100, 0xbc, 0x33, ctrl: true));
            Assert.True(Route(0x101, 0xbc, 0x33));
            // The scan code, independent of produced Cyrillic text or a remapped virtual key.
            Assert.True(Route(0x100, 0x46, 0x25, ctrl: true));
            Assert.True(Route(0x101, 0x46, 0x25));
            Assert.Equal(new[] { "F11", "F11", "F11", "Comma", "Comma", "KeyK", "KeyK" }, events.Select(e => e.Code));
            Assert.True(events[1].Repeat);
            Assert.Equal("keyup", events[2].Kind);
            Assert.False(events[2].Repeat);
            Export("native-shortcuts.json", events);
        }

        [Fact]
        public void NativeCaptionLeavesButtonNavigationModifiersAndSystemCloseToWindows()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            foreach (int key in new[] { 0x20, 0x0d, 0x09, 0x10, 0x11, 0x12, 0x5b, 0xa5 })
            {
                foreach (int message in new[] { 0x100, 0x101 })
                    Assert.False(adapter.Route(message, key, 0, true, true, false, false, false, true, _ => Assert.Fail("Button/modifier stolen")));
            }
            foreach (int message in new[] { 0x104, 0x105 })
                Assert.False(adapter.Route(message, 0x73, 0x3eL << 16, true, true, false, true, false, false, _ => Assert.Fail("Alt+F4 stolen")));
            Assert.False(adapter.Route(0x200, 0x7a, 0x57L << 16, true, true, false, false, false, false, _ => Assert.Fail("Not a key")));
        }

        [Fact]
        public void ModifiedButtonKeysReachMatcherButAltSpaceRemainsSystemOwned()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            Assert.True(adapter.Route(0x100, 0x0d, 0x1cL << 16, true, true, true, false, false, true, events.Add));
            Assert.True(adapter.Route(0x101, 0x0d, 0x1cL << 16, false, false, false, false, false, false, events.Add));
            Assert.True(adapter.Route(0x100, 0x09, 0x0fL << 16, true, true, true, false, false, false, events.Add));
            Assert.True(adapter.Route(0x101, 0x09, 0x0fL << 16, true, true, false, false, false, false, events.Add));
            Assert.False(adapter.Route(0x104, 0x20, 0x39L << 16, true, true, false, true, false, false, _ => Assert.Fail("Alt+Space stolen")));
            Assert.Equal(new[] { "Enter", "Enter", "Tab", "Tab" }, events.Select(e => e.Code));
            Export("native-modified-buttons.json", events);
        }

        [Fact]
        public void OwnershipPrecedesPostingAndIsRemovedBeforeReleaseCallback()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            Assert.True(adapter.Route(0x100, 0x7a, 0x57L << 16, true, true, false, false, false, false, _ =>
            {
                Assert.True(adapter.Owns(0x7a));
                Assert.True(adapter.Route(0x101, 0x7a, 0x57L << 16, false, false, false, false, false, false,
                    _ => Assert.False(adapter.Owns(0x7a))));
            }));
            Assert.False(adapter.Owns(0x7a));
        }

        [Fact]
        public void PaletteChangeWithEqualBooleansRefreshesThemeOnDispatcherAndCoalescesEvents()
        {
            SystemPalette first = new SystemPalette("#ffffff", "#000000", "#0000ff", "#ffffff", "#808080");
            SystemAppearanceSnapshot current = new SystemAppearanceSnapshot(false, true, first);
            Queue<Action> queue = new Queue<Action>();
            int reads = 0;
            using SystemAppearance observer = new SystemAppearance(() => { reads++; return current; }, () => "#112233", queue.Enqueue);
            List<TerminalTheme> paints = new List<TerminalTheme>();
            observer.AppearanceChanged += () => paints.Add(observer.Snapshot.ProjectTheme(Themes.BuiltIn));
            observer.Refresh();
            observer.Refresh();
            Assert.Single(queue);
            queue.Dequeue()();
            Assert.Empty(paints);
            current = current with { Palette = first with { Window = "#000000", WindowText = "#ffff00", Highlight = "#ffffff", HighlightText = "#000000" } };
            observer.Refresh();
            Assert.Empty(paints);
            queue.Dequeue()();
            Assert.Single(paints);
            Assert.Equal("#000000", paints[0].Background);
            Assert.Equal("#ffff00", paints[0].Foreground);
            Assert.Equal("#ffffff", paints[0].SelectionBackground);
            Assert.Equal("#000000", paints[0].SelectionForeground);
            Assert.False(observer.Dark);
            Assert.True(observer.Transparency);
            Assert.True(observer.HighContrast);
            observer.Refresh();
            observer.Dispose();
            queue.Dequeue()();
            observer.Refresh();
            Assert.Empty(queue);
            Assert.Equal(3, reads);
        }

        [Fact]
        public void ProductionTemplateUsesHighlightTextForBothPressedStatesAndDisabledWinsLast()
        {
            XDocument document = XDocument.Load(Source("MainWindow.xaml"));
            XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XElement template = document.Descendants(ns + "ControlTemplate").First(e => (string?)e.Attribute("TargetType") == "{x:Type local:CaptionButton}");
            XElement triggers = template.Element(ns + "ControlTemplate.Triggers")!;
            foreach (string state in new[] { "IsPressed", "NcPressed", "IsMouseOver", "NcHover" })
            {
                XElement trigger = triggers.Elements(ns + "MultiTrigger").Single(e => e.Descendants(ns + "Condition").Any(c => (string?)c.Attribute("Property") == "HighContrast" && (string?)c.Attribute("Value") == "True") &&
                    e.Descendants(ns + "Condition").Any(c => (string?)c.Attribute("Property") == state));
                Assert.Contains("SystemColors.HighlightTextBrushKey", trigger.Element(ns + "Setter")!.Attribute("Value")!.Value);
            }
            XElement disabled = triggers.Elements().Last();
            Assert.Equal("IsEnabled", (string?)disabled.Attribute("Property"));
            Assert.Equal("False", (string?)disabled.Attribute("Value"));
            Assert.Contains("SystemColors.GrayTextBrushKey", disabled.Element(ns + "Setter")!.Attribute("Value")!.Value);
            XElement focus = template.Descendants(ns + "Border").Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "focus");
            Assert.Equal("{TemplateBinding Foreground}", (string?)focus.Attribute("BorderBrush"));
        }

        [Fact]
        public void BootstrapAndLaterRefreshUseSameSnapshotProjectionAndExplicitPageBackgroundWins()
        {
            string bootstrap = File.ReadAllText(Source("MainWindow.xaml.cs"));
            int creation = bootstrap.IndexOf("nativePages = new NativePages(", StringComparison.Ordinal);
            int initialization = bootstrap.IndexOf("nativePages.SetTheme(CurrentTheme);", creation, StringComparison.Ordinal);
            Assert.True(creation >= 0 && initialization > creation);
            Assert.DoesNotContain("nativePages.SetTheme(theme)", bootstrap);
            string appearance = File.ReadAllText(Source("MainWindow.Appearance.cs"));
            Assert.Contains("nativePages?.SetTheme(CurrentTheme);", appearance);
            Assert.Contains("CurrentTheme => Library.Appearance.Snapshot.ProjectTheme(theme)", appearance);
            Assert.Contains("terminalBackground = Library.TerminalAppearance.BackgroundView", appearance);
            SystemAppearanceSnapshot snapshot = new SystemAppearanceSnapshot(true, true,
                new SystemPalette("#ffffff", "#000000", "#0000ff", "#ffffff", "#808080"));
            PageTheme page = PageTheme.Of(snapshot.ProjectTheme(Themes.BuiltIn), null);
            Assert.Equal("#ffffff", page.Background);
            Assert.Equal("#000000", page.Foreground);
            Assert.Equal("#123456", PageTheme.Of(snapshot.ProjectTheme(Themes.BuiltIn), "#123456").Background);
        }

        private static string Source(string file)
        {
            string root = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(root, "agshell.slnx"))) root = Path.GetDirectoryName(root)!;
            return Path.Combine(root, "src", "AgShell.App", file);
        }

        private static void Export(string file, object value)
        {
            if (Environment.GetEnvironmentVariable("AGSHELL_TEST_FIXTURES") is string folder)
                File.WriteAllText(Path.Combine(folder, file), JsonSerializer.Serialize(value, JsonOptions));
        }
    }
}
