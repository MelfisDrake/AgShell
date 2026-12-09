using System;
using System.Runtime.InteropServices;

namespace CustomCaptionProbe
{
    internal sealed record LayoutFrame(PixelBounds ClientScreen, PixelBounds Monitor, PixelBounds Work, PixelBounds? SimpleRegionScreen, int RegionKind, uint Dpi, long MonitorHandle)
    {
        public PixelBounds Clip => SimpleRegionScreen.HasValue ? ClientScreen.Intersect(Work).Intersect(SimpleRegionScreen.Value) : ClientScreen.Intersect(Work);
        public string ClipSource => SimpleRegionScreen.HasValue ? "client/work/simple-window-region" : "client/work; window-region-UNKNOWN";
    }

    internal static class LayoutNative
    {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; internal PixelBounds Pixels => new PixelBounds(Left, Top, Right, Bottom); }
        [StructLayout(LayoutKind.Sequential)] private struct Point { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { internal int Size; internal Rect Monitor, Work; internal uint Flags; }

        internal static LayoutFrame Read(IntPtr hwnd)
        {
            Point first = new Point();
            if (!GetClientRect(hwnd, out Rect client) || !ClientToScreen(hwnd, ref first)) throw new InvalidOperationException("Client geometry unavailable");
            IntPtr monitor = MonitorFromWindow(hwnd, 0);
            MonitorInfo info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            uint dpi = GetDpiForWindow(hwnd);
            if (monitor == IntPtr.Zero || !GetMonitorInfoW(monitor, ref info) || dpi == 0) throw new InvalidOperationException("Monitor/DPI unavailable");
            int kind = GetWindowRgnBox(hwnd, out Rect region);
            PixelBounds? simple = null;
            if (kind == 2 && GetWindowRect(hwnd, out Rect outer)) simple = new PixelBounds(region.Left + outer.Left, region.Top + outer.Top, region.Right + outer.Left, region.Bottom + outer.Top);
            return new LayoutFrame(new PixelBounds(first.X, first.Y, first.X + client.Right - client.Left, first.Y + client.Bottom - client.Top), info.Monitor.Pixels, info.Work.Pixels, simple, kind, dpi, monitor.ToInt64());
        }

        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int GetWindowRgnBox(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    }
}
