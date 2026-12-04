using System.Reflection;
using System.Runtime.InteropServices;
using AgShell.Core;

namespace AgShell.App.Tests
{
    public class NativeTopSurfaceTests
    {
        [Fact]
        public void NativeCopyPreservesAlphaAndLeavesTheClientRowUntouched()
        {
            BitmapInfo target = new BitmapInfo { Size = 40, Width = 2, Height = -2, Planes = 1, BitCount = 32 };
            IntPtr bitmap = CreateDIBSection(IntPtr.Zero, ref target, 0, out IntPtr bits, IntPtr.Zero, 0);
            Assert.NotEqual(IntPtr.Zero, bitmap);
            IntPtr dc = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            try
            {
                dc = CreateCompatibleDC(IntPtr.Zero);
                Assert.NotEqual(IntPtr.Zero, dc);
                previous = SelectObject(dc, bitmap);
                Assert.True(previous != IntPtr.Zero && previous != new IntPtr(-1));
                for (int index = 0; index < 4; index++) Marshal.WriteInt32(bits, index * 4, unchecked((int)0xFF123456));
                uint[] pixels = { WindowBackdropRendering.NativeTopPixel(40, 44, 52, 0.5), 0 };
                Type infoType = typeof(MainWindow).GetNestedType("NativeTopBitmapInfo", BindingFlags.NonPublic)!;
                object info = Activator.CreateInstance(infoType)!;
                infoType.GetField("Size")!.SetValue(info, (uint)Marshal.SizeOf(infoType));
                infoType.GetField("Width")!.SetValue(info, 2);
                infoType.GetField("Height")!.SetValue(info, -1);
                infoType.GetField("Planes")!.SetValue(info, (ushort)1);
                infoType.GetField("BitCount")!.SetValue(info, (ushort)32);
                MethodInfo copy = typeof(MainWindow).GetMethod("NativeTopSetDIBitsToDevice", BindingFlags.NonPublic | BindingFlags.Static)!;
                object?[] arguments = { dc, 0, 0, 2u, 1u, 0, 0, 0u, 1u, pixels, info, 0u };
                Assert.Equal(1, (int)copy.Invoke(null, arguments)!);
                Assert.True(GdiFlush());
                Assert.Equal(pixels[0], unchecked((uint)Marshal.ReadInt32(bits, 0)));
                Assert.Equal(0u, unchecked((uint)Marshal.ReadInt32(bits, 4)));
                Assert.Equal(0xFF123456u, unchecked((uint)Marshal.ReadInt32(bits, 8)));
                Assert.Equal(0xFF123456u, unchecked((uint)Marshal.ReadInt32(bits, 12)));
            }
            finally
            {
                if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                DeleteObject(bitmap);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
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

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GdiFlush();
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr value);
    }
}
