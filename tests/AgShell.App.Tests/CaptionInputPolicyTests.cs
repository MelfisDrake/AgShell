namespace AgShell.App.Tests
{
    public class CaptionInputPolicyTests
    {
        private static CaptionInputPolicy Input()
        {
            CaptionInputPolicy input = new CaptionInputPolicy();
            input.SetBounds(new CaptionBounds(-150, -25, -100, 5));
            return input;
        }

        [Fact]
        public void InsideReleaseInvokesExactlyOnceAndDuplicateDownCannotRearm()
        {
            CaptionInputPolicy input = Input();
            Assert.True(input.Press(-120, 0, true));
            Assert.False(input.Press(-120, 0, true));
            Assert.True(input.Release(-120, 0, true, true));
            Assert.False(input.Release(-120, 0, true, true));
        }

        [Theory]
        [InlineData(-100, 0, true, true)]
        [InlineData(-120, 5, true, true)]
        [InlineData(-120, 0, false, true)]
        [InlineData(-120, 0, true, false)]
        public void OutsideDeactivateAndCaptureLossCancel(double x, double y, bool active, bool captured)
        {
            CaptionInputPolicy input = Input();
            Assert.True(input.Press(-120, 0, true));
            Assert.False(input.Release(x, y, active, captured));
            Assert.False(input.OwnsPress);
        }

        [Fact]
        public void LayoutInvalidationHideDetachCancelAndDoubleClickCannotCompleteOldPress()
        {
            CaptionInputPolicy input = Input();
            Assert.False(input.Press(-120, 0, false));
            Assert.True(input.Press(-120, 0, true));
            input.SetBounds(default);
            Assert.False(input.Release(-120, 0, true, true));
            Assert.False(input.Press(-120, 0, true));
            input.SetBounds(new CaptionBounds(-140, -25, -90, 5));
            Assert.True(input.Press(-120, 0, true));
            input.Cancel();
            Assert.False(input.Release(-120, 0, true, true));
            Assert.False(new CaptionBounds(double.NaN, 0, 10, 20).Valid);
        }

        [Theory]
        [InlineData(-200, -30)]
        [InlineData(100, 400)]
        public void NativePackedCoordinatesStaySigned(int x, int y)
        {
            long packed = (ushort)x | ((long)(ushort)y << 16);
            Assert.Equal((x, y), CaptionBridge.ScreenCoordinates(new IntPtr(packed)));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        [InlineData(2)]
        public void ArrangedPixelsExcludeResizeAtTheProvidedScale(double scale)
        {
            CaptionBounds frame = new CaptionBounds(-1000, -100, 0, 600);
            CaptionBounds interior = frame.ExcludeResize(6, 6, 6, 6, scale, scale);
            CaptionBounds arranged = new CaptionBounds(-100, -100, 0, -50);
            CaptionBounds hit = arranged.Intersect(interior);
            Assert.Equal(-100 + 6 * scale, hit.Top);
            Assert.Equal(-6 * scale, hit.Right);
            Assert.False(hit.Contains(-3 * scale, -70));
            Assert.True(hit.Contains(-50, -70));
        }

        [Fact]
        public void NcAndManagedActionsShareOneOwnerAndReleaseBeforeInvocation()
        {
            CaptionInputPolicy input = Input();
            int zooms = 0;
            CaptionActions actions = new CaptionActions(_ => true, () => input.OwnsPress,
                () => Assert.Fail("Wrong target"), () => zooms++, () => Assert.Fail("Wrong target"));
            Assert.True(input.Press(-120, 0, true));
            Assert.False(actions.Invoke(CaptionAction.MaximizeRestore));
            if (input.Release(-120, 0, true, true)) Assert.True(actions.Invoke(CaptionAction.MaximizeRestore));
            Assert.False(input.Release(-120, 0, true, true));
            Assert.Equal(1, zooms);
        }

        [Fact]
        public void KeyboardAndAutomationUseTheSameTargetsAndRejectUnavailableOrReentrantActions()
        {
            bool available = true;
            List<string> calls = new List<string>();
            CaptionActions? actions = null;
            actions = new CaptionActions(_ => available, () => false, () => calls.Add("min"), () => calls.Add("zoom"), () =>
            {
                calls.Add("user-close");
                Assert.False(actions!.Invoke(CaptionAction.Close));
            });
            foreach (CaptionAction action in Enum.GetValues<CaptionAction>()) Assert.True(actions.Invoke(action));
            Assert.Equal(new[] { "min", "zoom", "user-close" }, calls);
            available = false;
            foreach (CaptionAction action in Enum.GetValues<CaptionAction>()) Assert.False(actions.Invoke(action));
        }

        [Fact]
        public void CaptionCloseAsksWithoutSettingAnsweredAndOnlyConfirmedCloseProceeds()
        {
            bool answered = false;
            int prompts = 0;
            bool cancelled = false;
            int closed = 0;
            CaptionActions actions = new CaptionActions(_ => true, () => false, () => Assert.Fail("Minimize"), () => Assert.Fail("Zoom"), () =>
            {
                if (UserWindowClose.Allow(answered, false, false, 2, () => cancelled = true, count => { Assert.True(cancelled); Assert.Equal(2, count); prompts++; })) closed++;
            });
            actions.Invoke(CaptionAction.Close);
            Assert.Equal(1, prompts);
            Assert.Equal(0, closed);
            Assert.False(answered);
            answered = true;
            actions.Invoke(CaptionAction.Close);
            Assert.Equal(1, prompts);
            Assert.Equal(1, closed);
        }

        [Theory]
        [InlineData(false, false, false, 0)]
        [InlineData(true, false, false, 2)]
        [InlineData(false, true, false, 2)]
        [InlineData(false, false, true, 2)]
        public void ExistingConfirmedAndApplicationCloseBypassesRemain(bool answered, bool shuttingDown, bool terminating, int sessions)
        {
            Assert.True(UserWindowClose.Allow(answered, shuttingDown, terminating, sessions, () => Assert.Fail("Unexpected cancellation"), _ => Assert.Fail("Unexpected prompt")));
        }
    }
}
