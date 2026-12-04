using System.Text.Json;

namespace AgShell.Core.Tests
{
    public class CaptionAppearanceRegressionTests
    {
        [Fact]
        public void RendererProjectionRetainsDirectSettingsIncludeAndResetPrecedence()
        {
            string folder = Directory.CreateTempSubdirectory().FullName;
            try
            {
                List<object> projections = new List<object>();
                (string Name, double? Saved, string Direct, string? Include, double Expected, bool Override)[] cases =
                {
                    ("ordinary translucent", .5, "", null, 0, false),
                    ("ordinary opaque", 1, "", null, 1, false),
                    ("unset opaque", null, "", null, 1, false),
                    ("include opaque", .5, "", "1", 1, true),
                    ("include fractional", .5, "", ".6", .6, true),
                    ("include transparent", .5, "", "0", 0, true),
                    ("include reset", .5, "", "", 1, true),
                    ("direct fractional", null, "background-opacity = .4", null, .4, true),
                    ("settings supersedes direct", .5, "background-opacity = .4", null, 0, false),
                    ("include supersedes both", .5, "background-opacity = .4", ".8", .8, true),
                };
                foreach ((string name, double? saved, string direct, string? include, double expected, bool explicitValue) in cases)
                {
                    string config = Path.Combine(folder, "ghostty.conf");
                    File.WriteAllText(config, direct + (include is null ? "" : "\nconfig-file = renderer.conf"));
                    if (include is not null) File.WriteAllText(Path.Combine(folder, "renderer.conf"), "background-opacity = " + include);
                    AppSettings settings = new AppSettings { BackgroundOpacity = saved };
                    TerminalAppearance resolved = GhosttyConfig.Load(config).Appearance.Resolve(settings);
                    Assert.Equal(expected, resolved.BackgroundView.Opacity);
                    Assert.Equal(explicitValue, resolved.BackgroundView.Override);
                    Assert.Equal(saved, settings.BackgroundOpacity);
                    projections.Add(new { name, terminalBackground = resolved.BackgroundView, hostOpacity = settings.EffectiveBackgroundOpacity });
                }
                if (Environment.GetEnvironmentVariable("AGSHELL_TEST_FIXTURES") is string output)
                    File.WriteAllText(Path.Combine(output, "renderer-settings.json"), JsonSerializer.Serialize(projections, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            }
            finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void SystemPaletteSnapshotControlsAllEffectiveThemeColorsWithoutChangingSavedTheme()
        {
            TerminalTheme saved = Themes.BuiltIn;
            SystemAppearanceSnapshot normal = new SystemAppearanceSnapshot(true, true, null);
            Assert.Same(saved, normal.ProjectTheme(saved));
            SystemAppearanceSnapshot highContrast = normal with { Palette = new SystemPalette("#ffffff", "#000000", "#0000ff", "#ffff00", "#808080") };
            TerminalTheme effective = highContrast.ProjectTheme(saved);
            Assert.Equal("#ffffff", effective.Background);
            Assert.Equal("#000000", effective.Foreground);
            Assert.Equal("#000000", effective.Cursor);
            Assert.Equal("#ffffff", effective.CursorText);
            Assert.Equal("#0000ff", effective.SelectionBackground);
            Assert.Equal("#ffff00", effective.SelectionForeground);
            Assert.Same(saved.Palette, effective.Palette);
            Assert.Same(saved, normal.ProjectTheme(saved));
            Assert.NotEqual(saved.Background, effective.Background);
        }
    }
}
