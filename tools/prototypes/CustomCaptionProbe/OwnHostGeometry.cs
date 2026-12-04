using System;
using System.Runtime.InteropServices;

namespace CustomCaptionProbe
{
    internal interface IOwnHostReader
    {
        bool Owns(IntPtr host, IntPtr root, int pid);
        NativeHostGeometry Read(IntPtr host, IntPtr root, int pid);
    }
    internal sealed record HostRect(int Left, int Top, int Right, int Bottom)
    {
        internal DiagnosticBounds Bounds => new DiagnosticBounds(Left, Top, Right, Bottom);
    }
    internal sealed record HostPoint(int X, int Y);
    internal sealed record HostRectRead(HostRect? Value, int? Error);
    internal sealed record HostPointRead(HostPoint? Value);

    internal static class OwnHostGeometry
    {
        internal static NativeHostGeometry Read(IntPtr host, IntPtr root, int pid, IOwnHostReader reader)
        {
            if (host == IntPtr.Zero || root == IntPtr.Zero || host == root || pid <= 0)
                return Unknown(host, root, pid, "reference", null);
            if (!reader.Owns(host, root, pid)) return Unknown(host, root, pid, "ownership-before", null);
            NativeHostGeometry result = reader.Read(host, root, pid);
            if (!reader.Owns(host, root, pid)) return Unknown(host, root, pid, "ownership-after", null);
            return result;
        }
        internal static NativeHostGeometry Capture(IntPtr host, IntPtr root, int pid, Func<HostRectRead> window,
            Func<HostRectRead> client, Func<int, int, HostPointRead> screen)
        {
            HostRectRead outer = window();
            if (outer.Value == null) return Unknown(host, root, pid, "GetWindowRect", outer.Error);
            HostRectRead local = client();
            if (local.Value == null) return Unknown(host, root, pid, "GetClientRect", local.Error);
            HostPointRead first = screen(local.Value.Left, local.Value.Top);
            if (first.Value == null) return Unknown(host, root, pid, "ClientToScreen-first", null);
            HostPointRead last = screen(local.Value.Right, local.Value.Bottom);
            if (last.Value == null) return Unknown(host, root, pid, "ClientToScreen-last", null);
            if (outer.Value.Right <= outer.Value.Left || outer.Value.Bottom <= outer.Value.Top ||
                local.Value.Right <= local.Value.Left || local.Value.Bottom <= local.Value.Top ||
                last.Value.X <= first.Value.X || last.Value.Y <= first.Value.Y)
                return Unknown(host, root, pid, "nonpositive-native-geometry", null);
            return new NativeHostGeometry(host.ToInt64(), root.ToInt64(), pid, outer.Value.Bounds, local.Value.Bounds,
                new DiagnosticBounds(first.Value.X, first.Value.Y, last.Value.X, last.Value.Y), "OBSERVED", null, null);
        }
        internal static NativeHostGeometry Unknown(IntPtr host, IntPtr root, int pid, string field, int? error) =>
            new NativeHostGeometry(host.ToInt64(), root.ToInt64(), pid, null, null, null, "UNKNOWN", field, error);
    }

    internal sealed class OwnHostNativeReader : IOwnHostReader
    {
        public bool Owns(IntPtr host, IntPtr root, int pid)
        {
            return GetWindowThreadProcessId(root, out uint rootPid) != 0 && rootPid == pid && GetAncestor(root, 2) == root &&
                GetWindowThreadProcessId(host, out uint hostPid) != 0 && hostPid == pid && GetAncestor(host, 2) == root;
        }
        public NativeHostGeometry Read(IntPtr host, IntPtr root, int pid) => OwnHostGeometry.Capture(host, root, pid,
            () => Rect(host, false), () => Rect(host, true), (x, y) => Screen(host, x, y));
        private static HostRectRead Rect(IntPtr host, bool client)
        {
            Marshal.SetLastPInvokeError(0);
            bool ok = client ? GetClientRect(host, out RECT rect) : GetWindowRect(host, out rect);
            int error = Marshal.GetLastPInvokeError();
            return ok ? new HostRectRead(new HostRect(rect.left, rect.top, rect.right, rect.bottom), null) :
                new HostRectRead(null, error == 0 ? null : error);
        }
        private static HostPointRead Screen(IntPtr host, int x, int y)
        {
            POINT point = new POINT { x = x, y = y };
            return ClientToScreen(host, ref point) ? new HostPointRead(new HostPoint(point.x, point.y)) : new HostPointRead(null);
        }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
        [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    }
}
