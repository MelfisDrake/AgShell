namespace AgShell.Core.Tests
{
    public class WindowChromeAppearanceTests
    {
        [Theory]
        [InlineData(0, false, 0, false)]
        [InlineData(0.5, false, 0.5, false)]
        [InlineData(0.5, true, 0.5, true)]
        [InlineData(1, true, 1, false)]
        public void AlphaAndBlurAreBackgroundOnly(double saved, bool blur, double alpha, bool effectiveBlur)
        {
            Assert.Equal(new WindowChromeAppearance(alpha, effectiveBlur), WindowChromeAppearance.Resolve(saved, blur, true, true, false, false));
        }

        [Theory]
        [InlineData(false, true, false, false, false)]
        [InlineData(true, false, false, false, false)]
        [InlineData(true, true, true, false, false)]
        [InlineData(true, true, false, true, false)]
        [InlineData(true, true, false, false, true)]
        public void TemporaryOpaquePresentationDoesNotChangeSavedInputs(bool supported, bool transparency, bool fullscreen, bool contrast, bool settingsPage)
        {
            AppSettings saved = new AppSettings { BackgroundOpacity = 0.5, BackgroundBlur = true };
            Assert.Equal(new WindowChromeAppearance(1, false), WindowChromeAppearance.Resolve(saved.EffectiveBackgroundOpacity,
                saved.BackgroundBlur == true, supported, transparency, fullscreen, contrast, settingsPage));
            Assert.Equal(0.5, saved.BackgroundOpacity);
            Assert.True(saved.BackgroundBlur);
            Assert.Equal(new WindowChromeAppearance(0.5, true), WindowChromeAppearance.Resolve(saved.EffectiveBackgroundOpacity,
                saved.BackgroundBlur == true, true, true, false, false));
        }

        [Fact]
        public void DefaultsAndStyleChangesKeepTheSameSavedPolicy()
        {
            AppSettings saved = new AppSettings();
            Assert.Equal(new WindowChromeAppearance(1, false), WindowChromeAppearance.Resolve(saved.EffectiveBackgroundOpacity, saved.BackgroundBlur == true, true, true, false, false));
            saved.BackgroundOpacity = 0;
            foreach (string mode in new[] { "normal", "compact", "hidden", "normal" })
            {
                saved.ToolbarMode = mode;
                Assert.Equal(new WindowChromeAppearance(0, false), WindowChromeAppearance.Resolve(saved.EffectiveBackgroundOpacity, false, true, true, false, false));
            }
            Assert.Null(saved.BackgroundBlur);
        }
    }
}
