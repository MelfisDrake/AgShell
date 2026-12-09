using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Shell;
using AgShell.Core;

namespace AgShell.App
{
    public partial class MainWindow
    {
        private bool PaintTranslucentNativeTop(IntPtr handle)
        {
            if (theme is null || chrome.NonClientFrameEdges != NonClientFrameEdges.Top) return false;
            WindowChromeAppearance appearance = ChromeAppearance;
            if (appearance.Opacity >= 1) return false;
            if (!ChromeGetWindowRect(handle, out ChromeRect frame) || !NativeTopGetClientRect(handle, out ChromeRect client)) return false;
            ChromePoint origin = new ChromePoint();
            if (!ChromeClientToScreen(handle, ref origin)) return false;
            int width = frame.Right - frame.Left;
            int height = origin.Y - frame.Top;
            uint dpi = ChromeGetDpiForWindow(handle);
            int maximumHeight = (int)Math.Ceiling(chrome.ResizeBorderThickness.Top * dpi / 96.0);
            if (width <= 0 || height <= 0 || height > maximumHeight || origin.X != frame.Left ||
                client.Right - client.Left != width || client.Bottom - client.Top + height != frame.Bottom - frame.Top) return false;
            Color color = (Color)ColorConverter.ConvertFromString(CurrentTheme.Background);
            uint[] pixels = new uint[checked(width * height)];
            Array.Fill(pixels, WindowBackdropRendering.NativeTopPixel(color.R, color.G, color.B, appearance.Opacity));
            NativeTopBitmapInfo bitmap = new NativeTopBitmapInfo
            {
                Size = (uint)Marshal.SizeOf<NativeTopBitmapInfo>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32,
            };
            IntPtr dc = NativeTopGetWindowDC(handle);
            if (dc == IntPtr.Zero) return false;
            try
            {
                // Copy premultiplied alpha; blending over the old opaque NC paint would retain its opacity.
                return NativeTopSetDIBitsToDevice(dc, 0, 0, (uint)width, (uint)height, 0, 0, 0,
                    (uint)height, pixels, ref bitmap, 0) == height;
            }
            finally { NativeTopReleaseDC(handle, dc); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeTopBitmapInfo
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }

        [DllImport("user32.dll", EntryPoint = "GetClientRect")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool NativeTopGetClientRect(IntPtr window, out ChromeRect rect);
        [DllImport("user32.dll", EntryPoint = "GetWindowDC")]
        private static extern IntPtr NativeTopGetWindowDC(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "ReleaseDC")]
        private static extern int NativeTopReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", EntryPoint = "SetDIBitsToDevice")]
        private static extern int NativeTopSetDIBitsToDevice(IntPtr dc, int x, int y, uint width, uint height,
            int sourceX, int sourceY, uint startScan, uint lines, [In] uint[] pixels, ref NativeTopBitmapInfo bitmap, uint usage);
    }
}
