using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CustomCaptionProbe
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Margins { internal int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Blur { internal uint Flags; internal int Enable; internal IntPtr Region; internal int Transition; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Rectangle
        {
            internal int Left, Top, Right, Bottom;
            internal bool Intersects(Rectangle other) => Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
            internal bool Contains(Rectangle other) => Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Point { internal int X, Y; }

        internal static void NoActivate(IntPtr hwnd)
        {
            int style = GetWindowLongW(hwnd, -20);
            SetWindowLongW(hwnd, -20, style | 0x08000000);
            if ((GetWindowLongW(hwnd, -20) & 0x08000000) == 0) throw new InvalidOperationException("NOACTIVATE not set");
        }

        internal static object InitializeAlpha(IntPtr hwnd)
        {
            int style = GetWindowLongW(hwnd, -16);
            int extendedStyle = GetWindowLongW(hwnd, -20);
            const int requiredStyle = 0x00CF0000;
            if ((style & requiredStyle) != requiredStyle || (extendedStyle & 0x00080000) != 0) throw new InvalidOperationException("Unexpected window style");
            int none = 1;
            int backdropHr = DwmSetWindowAttribute(hwnd, 38, ref none, 4);
            Marshal.ThrowExceptionForHR(backdropHr);
            Margins margins = new Margins();
            int marginsHr = DwmExtendFrameIntoClientArea(hwnd, ref margins);
            Marshal.ThrowExceptionForHR(marginsHr);
            IntPtr region = CreateRectRgn(-1, -1, 0, 0);
            if (region == IntPtr.Zero) throw new InvalidOperationException("Region allocation failed");
            int alphaHr;
            try
            {
                Blur blur = new Blur { Flags = 3, Enable = 1, Region = region };
                alphaHr = DwmEnableBlurBehindWindow(hwnd, ref blur);
                Marshal.ThrowExceptionForHR(alphaHr);
            }
            finally { DeleteObject(region); }
            return new { backdropHr, marginsHr, alphaHr, margins = "0,0,0,0", region = "-1,-1,0,0",
                style, extendedStyle };
        }

        private static Rectangle ClientScreenRect(IntPtr hwnd)
        {
            if (!GetClientRect(hwnd, out Rectangle rect)) throw new InvalidOperationException("Client rect unavailable");
            Point point = new Point();
            if (!ClientToScreen(hwnd, ref point)) throw new InvalidOperationException("Screen mapping unavailable");
            return new Rectangle { Left = point.X, Top = point.Y, Right = point.X + rect.Right, Bottom = point.Y + rect.Bottom };
        }

        private static void Guard(IntPtr probe, IntPtr witness, Rectangle rect)
        {
            if (!IsWindowVisible(probe) || !IsWindowVisible(witness) || IsIconic(probe) || IsIconic(witness)) throw new InvalidOperationException("Own windows unavailable");
            if (!ClientScreenRect(witness).Contains(rect)) throw new InvalidOperationException("Capture must be inside own witness");
            bool foundProbe = false;
            IntPtr current = GetTopWindow(IntPtr.Zero);
            for (int count = 0; current != IntPtr.Zero && count < 4096; count++, current = GetWindow(current, 2))
            {
                if (current == probe) { foundProbe = true; continue; }
                if (current == witness)
                {
                    if (foundProbe) return;
                    throw new InvalidOperationException("Probe is below witness");
                }
                if (!IsWindowVisible(current) || IsIconic(current)) continue;
                int result = DwmGetWindowAttribute(current, 14, out int cloaked, 4);
                if (result < 0) throw new InvalidOperationException("Cannot establish occlusion");
                if (cloaked != 0) continue;
                if (!GetWindowRect(current, out Rectangle other)) throw new InvalidOperationException("Cannot read occluder bounds");
                if (other.Intersects(rect)) throw new InvalidOperationException("Another window intersects own capture rect");
            }
            throw new InvalidOperationException("Own windows missing or enumeration bound exceeded");
        }

        internal static void CaptureOwn(IntPtr probe, IntPtr witness, string path)
        {
            Marshal.ThrowExceptionForHR(DwmFlush());
            Rectangle rect = ClientScreenRect(probe);
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width <= 0 || height <= 0 || width > 2400 || height > 1600) throw new InvalidOperationException("Capture size outside bound");
            Guard(probe, witness, rect);
            IntPtr dc = GetDC(probe);
            if (dc == IntPtr.Zero) throw new InvalidOperationException("Own DC unavailable");
            IntPtr memory = IntPtr.Zero;
            IntPtr bitmap = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            try
            {
                memory = CreateCompatibleDC(dc);
                bitmap = CreateCompatibleBitmap(dc, width, height);
                if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new InvalidOperationException("Capture allocation failed");
                previous = SelectObject(memory, bitmap);
                if (previous == IntPtr.Zero || previous == new IntPtr(-1)) throw new InvalidOperationException("Capture selection failed");
                if (!BitBlt(memory, 0, 0, width, height, dc, 0, 0, 0x00CC0020)) throw new InvalidOperationException("Own rect copy failed");
                Guard(probe, witness, rect);
                if (!ClientScreenRect(probe).Equals(rect)) throw new InvalidOperationException("Own rect moved during capture");
                BitmapSource pixels = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(pixels));
                using (FileStream stream = File.Create(path)) encoder.Save(stream);
            }
            finally
            {
                if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(memory, previous);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (memory != IntPtr.Zero) DeleteDC(memory);
                ReleaseDC(probe, dc);
            }
        }

        [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr hwnd, int index, int value);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
        [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref Blur blur);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rectangle rect);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rectangle rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
    }
}
