namespace AgShell.App
{
    internal sealed record NativeShortcutKey(string Type, string Kind, string Code, string Key,
        bool CtrlKey, bool AltKey, bool MetaKey, bool ShiftKey, bool Repeat);

    internal sealed class CaptionShortcutKeys
    {
        private readonly HashSet<int> owned = new HashSet<int>();
        private bool observingModifiers;

        internal bool Owns(int virtualKey) => owned.Contains(virtualKey);

        internal bool Route(int message, int virtualKey, long bits, bool focused, bool allowed,
            bool ctrl, bool alt, bool meta, bool shift, Action<NativeShortcutKey> post)
        {
            if (message is not (0x0100 or 0x0101 or 0x0104 or 0x0105)) return false;
            bool up = message is 0x0101 or 0x0105;
            string? modifier = virtualKey switch
            {
                0x10 or 0xa0 or 0xa1 => "Shift", 0x11 or 0xa2 or 0xa3 => "Control",
                0x12 or 0xa4 or 0xa5 => "Alt", 0x5b or 0x5c => "Meta", 0x14 => "CapsLock", _ => null,
            };
            if (modifier is not null)
            {
                if (observingModifiers)
                {
                    observingModifiers = ctrl;
                    string side = virtualKey is 0xa1 or 0xa3 or 0xa5 or 0x5c ||
                        (bits & (1L << 24)) != 0 || modifier == "Shift" && ((bits >> 16) & 0xff) == 0x36 ? "Right" : "Left";
                    post(new NativeShortcutKey("captionKey", up ? "keyup" : "keydown",
                        modifier == "CapsLock" ? modifier : modifier + side, modifier,
                        ctrl, alt, meta, shift, !up && (bits & (1L << 30)) != 0));
                }
                return false;
            }
            // A fresh down proves any previous ownership of this VK has expired, even if its up was lost outside.
            if (!up && (bits & (1L << 30)) == 0) owned.Remove(virtualKey);
            bool wasOwned = owned.Contains(virtualKey);
            if (up && !wasOwned) return false;
            if (!wasOwned && (!focused || !allowed)) return false;
            if (!wasOwned && ((virtualKey is 0x20 or 0x0d or 0x09) && !ctrl && !alt && !meta ||
                virtualKey == 0x20 && alt && !ctrl && !meta ||
                alt && virtualKey == 0x73)) return false;
            string code = PhysicalCode((int)((bits >> 16) & 0xff), (bits & (1L << 24)) != 0, virtualKey);
            if (code.Length == 0) return false;
            if (up) owned.Remove(virtualKey);
            else
            {
                owned.Add(virtualKey);
                if (ctrl) observingModifiers = true;
            }
            // Own the press before posting: its action can synchronously move or hide caption focus.
            post(new NativeShortcutKey("captionKey", up ? "keyup" : "keydown", code,
                code.StartsWith("Key", StringComparison.Ordinal) ? code[3..].ToLowerInvariant()
                    : code.StartsWith("Digit", StringComparison.Ordinal) ? code[5..] : code,
                ctrl, alt, meta, shift, !up && (bits & (1L << 30)) != 0));
            return true;
        }

        internal static string PhysicalCode(int scan, bool extended, int virtualKey)
        {
            const string letters = "QWERTYUIOPASDFGHJKLZXCVBNM";
            int[] positions = { 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1e, 0x1f, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x2c, 0x2d, 0x2e, 0x2f, 0x30, 0x31, 0x32 };
            int letter = Array.IndexOf(positions, scan);
            if (letter >= 0) return "Key" + letters[letter];
            if (scan is >= 2 and <= 11) return "Digit" + (scan == 11 ? 0 : scan - 1);
            if (virtualKey is >= 0x70 and <= 0x87) return "F" + (virtualKey - 0x6f);
            return scan switch
            {
                0x01 => "Escape", 0x0c => "Minus", 0x0d => "Equal", 0x0e => "Backspace", 0x0f => "Tab",
                0x1a => "BracketLeft", 0x1b => "BracketRight", 0x1c => extended ? "NumpadEnter" : "Enter",
                0x27 => "Semicolon", 0x28 => "Quote", 0x29 => "Backquote", 0x2b => "Backslash",
                0x33 => "Comma", 0x34 => "Period", 0x35 => extended ? "NumpadDivide" : "Slash",
                0x37 => "NumpadMultiply", 0x39 => "Space", 0x45 => "NumLock", 0x46 => "ScrollLock",
                0x47 => extended ? "Home" : "Numpad7", 0x48 => extended ? "ArrowUp" : "Numpad8",
                0x49 => extended ? "PageUp" : "Numpad9", 0x4a => "NumpadSubtract",
                0x4b => extended ? "ArrowLeft" : "Numpad4", 0x4c => "Numpad5",
                0x4d => extended ? "ArrowRight" : "Numpad6", 0x4e => "NumpadAdd",
                0x4f => extended ? "End" : "Numpad1", 0x50 => extended ? "ArrowDown" : "Numpad2",
                0x51 => extended ? "PageDown" : "Numpad3", 0x52 => extended ? "Insert" : "Numpad0",
                0x53 => extended ? "Delete" : "NumpadDecimal", 0x56 => "IntlBackslash", _ => "",
            };
        }
    }
}
