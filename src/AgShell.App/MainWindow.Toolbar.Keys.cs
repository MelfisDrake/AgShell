using System.Runtime.InteropServices;

namespace AgShell.App
{
    public partial class MainWindow
    {
        private long toolbarPopoverToken;

        private bool ForwardToolbarKey(int message, IntPtr wParam, IntPtr lParam)
        {
            if (toolbarPopup?.IsOpen != true || message is not (0x0100 or 0x0101 or 0x0104 or 0x0105)) return false;
            if (!UiActionsEnabled) { CloseToolbarPopover(true); return true; }
            int virtualKey = wParam.ToInt32();
            if (virtualKey is 0x10 or 0x11 or 0x12 or 0x5b or 0x5c or >= 0xa0 and <= 0xa5) return false;
            bool ctrl = ToolbarKeyDown(0x11);
            bool alt = ToolbarKeyDown(0x12);
            bool meta = ToolbarKeyDown(0x5b) || ToolbarKeyDown(0x5c);
            bool function = virtualKey is >= 0x70 and <= 0x87;
            if ((!ctrl && !alt && !meta && !function) || virtualKey == 0x1b) return false;
            long bits = lParam.ToInt64();
            int scan = (int)((bits >> 16) & 0xff);
            bool extended = (bits & (1L << 24)) != 0;
            string code = CaptionShortcutKeys.PhysicalCode(scan, extended, virtualKey);
            if (code.Length == 0) return false;
            string key = code.StartsWith("Key", StringComparison.Ordinal) ? code[3..].ToLowerInvariant()
                : code.StartsWith("Digit", StringComparison.Ordinal) ? code[5..] : code;
            Post(new
            {
                type = "toolbarKey", token = toolbarPopoverToken,
                kind = message is 0x0101 or 0x0105 ? "keyup" : "keydown",
                code, key, ctrlKey = ctrl, altKey = alt, metaKey = meta, shiftKey = ToolbarKeyDown(0x10),
                repeat = (bits & (1L << 30)) != 0,
            });
            return true;
        }

        private static bool ToolbarKeyDown(int key) => (ToolbarGetKeyState(key) & 0x8000) != 0;
        [DllImport("user32.dll", EntryPoint = "GetKeyState")] private static extern short ToolbarGetKeyState(int key);
    }
}
