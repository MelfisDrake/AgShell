using System.IO;
using System.Text.Json;

namespace AgShell.App.Tests
{
    public class CaptionShortcutLifecycleTests
    {
        private static long Bits(int scan, bool repeat = false, bool extended = false) =>
            ((long)scan << 16) | (repeat ? 1L << 30 : 0) | (extended ? 1L << 24 : 0);

        [Theory]
        [InlineData(0x20, 0x39)]
        [InlineData(0x0d, 0x1c)]
        [InlineData(0x09, 0x0f)]
        [InlineData(0x4b, 0x25)]
        public void FreshPressAfterOutsideReleaseRechecksCurrentRecipient(int key, int scan)
        {
            foreach ((bool focused, bool allowed) in new[] { (true, true), (false, true), (true, false) })
            {
                if (key == 0x4b && focused && allowed) continue;
                CaptionShortcutKeys adapter = new CaptionShortcutKeys();
                Assert.True(adapter.Route(0x100, key, Bits(scan), true, true, true, false, false, false, _ => { }));
                // No key-up arrives from the other app. Bit30=0 proves this is a new press.
                Assert.False(adapter.Route(0x100, key, Bits(scan), focused, allowed, false, false, false, false,
                    _ => Assert.Fail("Fresh press belongs to current recipient")));
                Assert.False(adapter.Owns(key));
                Assert.False(adapter.Route(0x101, key, Bits(scan), false, false, false, false, false, false,
                    _ => Assert.Fail("Unowned release")));
            }
        }

        [Fact]
        public void HeldRepeatAndReleaseSurviveRecipientAndGateChangesWithoutBlindReset()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            Assert.True(adapter.Route(0x100, 0x0d, Bits(0x1c, extended: true), true, true, true, false, false, true, events.Add));
            Assert.True(adapter.Route(0x100, 0x0d, Bits(0x1c, repeat: true, extended: true), false, false, true, false, false, true, events.Add));
            Assert.True(adapter.Route(0x101, 0x0d, Bits(0x1c, extended: true), false, false, false, false, false, false, e =>
            {
                Assert.False(adapter.Owns(0x0d));
                Assert.False(adapter.Route(0x101, 0x0d, Bits(0x1c, extended: true), true, true, false, false, false, false,
                    _ => Assert.Fail("Reentrant duplicate release")));
                events.Add(e);
            }));
            Assert.Equal(new[] { "NumpadEnter", "NumpadEnter", "NumpadEnter" }, events.Select(e => e.Code));
            Assert.True(events[1].Repeat);
            Assert.False(adapter.Owns(0x0d));
        }

        [Fact]
        public void ModifierReleaseIsObservedWithoutCaptureAfterCaptionFocusAndHwndMove()
        {
            foreach (bool reverse in new[] { false, true })
            {
                CaptionShortcutKeys adapter = new CaptionShortcutKeys();
                List<NativeShortcutKey> events = new List<NativeShortcutKey>();
                Assert.True(adapter.Route(0x100, 0x09, Bits(0x0f), true, true, true, false, false, reverse, events.Add));
                Assert.True(adapter.Route(0x101, 0x09, Bits(0x0f), false, false, true, false, false, reverse, events.Add));
                Assert.False(adapter.Route(0x101, 0x11, Bits(0x1d), false, false, false, false, false, reverse, events.Add));
                Export(reverse ? "caption-switcher-reverse.json" : "caption-switcher.json", events);
                Assert.Equal(new[] { "Tab", "Tab", "Control" }, events.Select(e => e.Key));
                Assert.False(adapter.Owns(0x09));
                Assert.False(adapter.Owns(0x11));
                int count = events.Count;
                Assert.False(adapter.Route(0x101, 0x10, Bits(0x2a), false, false, false, false, false, false, events.Add));
                Assert.Equal(count, events.Count);
            }
        }

        [Fact]
        public void FreshModifiedPressReplacesStaleOwnershipAndStillReleasesOnce()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            foreach (bool repeat in new[] { false, false, true })
                Assert.True(adapter.Route(0x100, 0x7a, Bits(0x57, repeat), true, true, false, false, false, false, events.Add));
            Assert.True(adapter.Route(0x101, 0x7a, Bits(0x57), true, true, false, false, false, false, events.Add));
            Assert.False(adapter.Route(0x101, 0x7a, Bits(0x57), true, true, false, false, false, false, events.Add));
            Assert.Equal(new[] { false, false, true, false }, events.Select(e => e.Repeat));
            Export("caption-fresh.json", events);
        }

        [Fact]
        public void UnrelatedOrUnknownReleaseCannotDiscardAHeldContinuation()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            Assert.True(adapter.Route(0x100, 0x20, Bits(0x39), true, true, true, false, false, false, _ => { }));
            Assert.False(adapter.Route(0x101, 0xff, 0, false, false, false, false, false, false, _ => Assert.Fail("Unknown up")));
            Assert.False(adapter.Route(0x200, 0x20, 0, false, false, false, false, false, false, _ => Assert.Fail("Not keyboard")));
            Assert.False(adapter.Route(0x100, 0x4b, Bits(0x25), false, false, false, false, false, false, _ => Assert.Fail("Other recipient")));
            Assert.True(adapter.Owns(0x20));
            Assert.True(adapter.Route(0x100, 0x20, Bits(0x39, repeat: true), false, false, false, false, false, false, _ => { }));
            Assert.True(adapter.Route(0x101, 0x20, Bits(0x39), false, false, false, false, false, false, _ => { }));
            Assert.False(adapter.Owns(0x20));
        }

        [Fact]
        public void ModifierObservationKeepsControlHoldAndEndsBeforeReentrantCallback()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            Assert.True(adapter.Route(0x100, 0x09, Bits(0x0f), true, true, true, false, false, true, events.Add));
            Assert.False(adapter.Route(0x101, 0x10, Bits(0x36), false, false, true, false, false, false, events.Add));
            Assert.Equal("ShiftRight", events[1].Code);
            Assert.False(adapter.Route(0x101, 0x11, Bits(0x1d, extended: true), false, false, false, false, false, false, e =>
            {
                events.Add(e);
                Assert.False(adapter.Route(0x101, 0x11, Bits(0x1d, extended: true), false, false, false, false, false, false,
                    _ => Assert.Fail("Modifier observation must end before Post")));
            }));
            Assert.Equal("ControlRight", events[2].Code);
            Assert.False(adapter.Owns(0x10));
            Assert.False(adapter.Owns(0x11));
            Export("caption-modifiers.json", events);
            Assert.True(adapter.Route(0x101, 0x09, Bits(0x0f), false, false, false, false, false, false, _ => { }));
        }

        [Fact]
        public void EscapeKeepsItsReleaseAndFinalModifierObservation()
        {
            CaptionShortcutKeys adapter = new CaptionShortcutKeys();
            List<NativeShortcutKey> events = new List<NativeShortcutKey>();
            foreach ((int key, int scan) in new[] { (0x09, 0x0f), (0x1b, 0x01) })
            {
                Assert.True(adapter.Route(0x100, key, Bits(scan), true, true, true, false, false, false, events.Add));
                Assert.True(adapter.Route(0x101, key, Bits(scan), false, false, true, false, false, false, events.Add));
                Assert.False(adapter.Owns(key));
            }
            Assert.False(adapter.Route(0x101, 0x11, Bits(0x1d), false, false, false, false, false, false, events.Add));
            Export("caption-switcher-cancel.json", events);
        }

        private static void Export(string name, object value)
        {
            if (Environment.GetEnvironmentVariable("AGSHELL_TEST_FIXTURES") is string folder)
                File.WriteAllText(Path.Combine(folder, name), JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        }
    }
}
