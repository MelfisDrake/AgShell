namespace AgShell.Core.Tests
{
    public class WindowBackdropRenderingTests
    {
        [Theory]
        [InlineData(0, 0x00000000u)]
        [InlineData(0.5, 0x8014161Au)]
        [InlineData(1, 0xFF282C34u)]
        public void NativeTopUsesPremultipliedThemeTintWithoutOpaqueAlpha(double opacity, uint expected)
        {
            Assert.Equal(expected, WindowBackdropRendering.NativeTopPixel(40, 44, 52, opacity));
        }

        [Theory]
        [InlineData(false, true, true, 0)]
        [InlineData(true, true, true, 0)]
        [InlineData(true, false, true, 1)]
        [InlineData(false, false, true, null)]
        [InlineData(false, true, false, null)]
        [InlineData(false, false, false, null)]
        public void FinalCaptionPaintingKeepsHiddenTranslucencyWithTheWindowStyle(bool blur, bool nativeTop, bool translucent, int? expected)
        {
            Assert.Equal(expected, WindowBackdropRendering.CaptionPaintingPolicy(blur, nativeTop, translucent));
        }

        [Fact]
        public void BlurReassertsEnabledWhenWindowChromeMayHaveDisabledRendering()
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            List<int> policies = new List<int>();
            bool enabled = false;
            bool Apply(int policy)
            {
                policies.Add(policy);
                enabled = policy == 2;
                return true;
            }
            Assert.True(rendering.Update(true, false, () => { enabled = false; return true; }, Apply));
            Assert.True(enabled);
            enabled = false;
            Assert.True(rendering.Update(true, false, () => { enabled = false; return true; }, Apply));
            Assert.True(enabled);
            Assert.Equal(new[] { 0, 2, 0, 2 }, policies);
        }

        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 2)]
        public void LeavingBlurRestoresStylePolicyOrKeepsTheNativeTop(bool nativeTop, int expected)
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            List<int> policies = new List<int>();
            bool Apply(int policy) { policies.Add(policy); return true; }
            Assert.True(rendering.Update(true, nativeTop, () => true, Apply));
            Assert.True(rendering.Update(false, nativeTop, () => true, Apply));
            Assert.True(rendering.Update(false, nativeTop, () => true, Apply));
            Assert.Equal(nativeTop ? new[] { 0, 2, 0, 2, 0, 2 } : new[] { 0, 2, expected }, policies);
        }

        [Fact]
        public void FailedReleaseRemainsPendingUntilItSucceeds()
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            Assert.True(rendering.Update(true, false, () => true, _ => true));
            Assert.False(rendering.Update(false, false, () => true, _ => false));
            int restored = -1;
            Assert.True(rendering.Update(false, false, () => true, policy => { restored = policy; return true; }));
            Assert.Equal(0, restored);
        }

        [Fact]
        public void LeavingTheNativeTopReleasesItsRenderingAfterReset()
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            List<int> policies = new List<int>();
            bool Apply(int policy) { policies.Add(policy); return true; }
            Assert.True(rendering.Update(false, true, () => true, Apply));
            Assert.True(rendering.Update(false, false, () => true, Apply));
            Assert.Equal(new[] { 0, 2, 0 }, policies);
        }

        [Fact]
        public void FailedSurfaceResetDoesNotRequestAFrame()
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            Assert.False(rendering.Update(true, false, () => false, _ => throw new InvalidOperationException()));
        }

        [Fact]
        public void NoBlurDoesNotTakeOverTheExistingFramePolicy()
        {
            WindowBackdropRendering rendering = new WindowBackdropRendering();
            Assert.True(rendering.Update(false, false, () => true, _ => throw new InvalidOperationException()));
            Assert.False(rendering.Update(true, false, () => true, _ => false));
        }
    }
}
