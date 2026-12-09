using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using AgShell.Protocol;

namespace AgShell.App
{
    internal sealed class CaptionBridge : IDisposable
    {
        private const int HitMaxButton = 9;
        private readonly Window window;
        private readonly CaptionButton button;
        private readonly Action activate;
        private readonly IntPtr hwnd;
        private readonly Subclass callback;
        private readonly CaptionInputPolicy input = new CaptionInputPolicy();
        private bool tracking;
        private bool disposed;
        internal bool OwnsPress => input.OwnsPress;

        internal CaptionBridge(Window window, CaptionButton button, Action activate)
        {
            this.window = window;
            this.button = button;
            this.activate = activate;
            hwnd = new WindowInteropHelper(window).Handle;
            callback = Dispatch;
            if (!SetWindowSubclass(hwnd, callback, new UIntPtr(0x434150), UIntPtr.Zero))
                throw new InvalidOperationException("Could not attach caption bridge");
            button.LayoutUpdated += Layout;
            button.IsVisibleChanged += Availability;
            button.IsEnabledChanged += Availability;
            window.IsVisibleChanged += Availability;
            window.IsEnabledChanged += Availability;
            window.LocationChanged += Changed;
            window.SizeChanged += Size;
            window.StateChanged += Changed;
            window.Deactivated += Deactivated;
            Refresh();
        }

        private void Layout(object? sender, EventArgs e) => Refresh();
        private void Availability(object sender, DependencyPropertyChangedEventArgs e) { Cancel(); Refresh(); }
        private void Changed(object? sender, EventArgs e) { Cancel(); Refresh(); }
        private void Size(object sender, SizeChangedEventArgs e) { Cancel(); Refresh(); }
        private void Deactivated(object? sender, EventArgs e) => Cancel();

        internal void Refresh()
        {
            CaptionBounds next = default;
            if (!disposed && window.IsVisible && window.IsEnabled && window.WindowState != WindowState.Minimized &&
                button.IsVisible && button.IsEnabled && button.IsArrangeValid && button.IsMeasureValid &&
                button.ActualWidth > 0 && button.ActualHeight > 0 && PresentationSource.FromVisual(button) is HwndSource source && source.CompositionTarget is not null)
            {
                Point start = button.PointToScreen(new Point());
                Point end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
                Rect bounds = new Rect(start, end);
                if (window.WindowState == WindowState.Normal)
                {
                    if (!GetWindowRect(hwnd, out NativeRect frame)) bounds = Rect.Empty;
                    else
                    {
                        Thickness resize = WindowChrome.GetWindowChrome(window).ResizeBorderThickness;
                        Matrix scale = source.CompositionTarget.TransformToDevice;
                        CaptionBounds interior = new CaptionBounds(frame.Left, frame.Top, frame.Right, frame.Bottom)
                            .ExcludeResize(resize.Left, resize.Top, resize.Right, resize.Bottom, scale.M11, scale.M22);
                        CaptionBounds clipped = new CaptionBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom).Intersect(interior);
                        bounds = clipped.Valid ? new Rect(new Point(clipped.Left, clipped.Top), new Point(clipped.Right, clipped.Bottom)) : Rect.Empty;
                    }
                }
                if (!bounds.IsEmpty) next = new CaptionBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
            }
            if (next != input.Bounds)
            {
                Cancel();
                input.SetBounds(next);
                StopTracking();
            }
        }

        private void Visual(bool hover, bool pressed)
        {
            button.NcHover = hover;
            button.NcPressed = pressed;
        }

        private void Cancel()
        {
            bool owned = input.OwnsPress;
            input.Cancel();
            Visual(false, false);
            if (owned && GetCapture() == hwnd) ReleaseCapture();
        }

        private bool Inside(Point point)
        {
            Refresh();
            return input.Bounds.Contains(point.X, point.Y);
        }

        internal static (int X, int Y) ScreenCoordinates(IntPtr packed) =>
            (unchecked((short)packed.ToInt64()), unchecked((short)(packed.ToInt64() >> 16)));

        private Point Coordinates(IntPtr packed, bool client)
        {
            (int x, int y) = ScreenCoordinates(packed);
            if (!client) return new Point(x, y);
            NativePoint point = new NativePoint { X = x, Y = y };
            return ClientToScreen(hwnd, ref point) ? new Point(point.X, point.Y) : new Point(double.NaN, double.NaN);
        }

        private IntPtr Dispatch(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
        {
            try { return Process(handle, message, wParam, lParam); }
            catch (Exception exception)
            {
                // Managed exceptions must not unwind through the native subclass.
                Cancel();
                input.SetBounds(default);
                Log.Error("CaptionBridge", exception.ToString());
                if (((message is 0x00A1 or 0x00A2 or 0x00A3) && wParam.ToInt64() == HitMaxButton) || message == 0x0202) return IntPtr.Zero;
                return DefSubclassProc(handle, message, wParam, lParam);
            }
        }

        private IntPtr Process(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam)
        {
            if (message == 0x0082) { Dispose(); return DefSubclassProc(handle, message, wParam, lParam); }
            if (disposed) return DefSubclassProc(handle, message, wParam, lParam);
            if (message == 0x0084 && Inside(Coordinates(lParam, false))) return new IntPtr(HitMaxButton);
            if (message == 0x00A0)
            {
                bool inside = wParam.ToInt64() == HitMaxButton && Inside(Coordinates(lParam, false));
                Visual(inside, input.OwnsPress && inside);
                if (inside && !tracking)
                {
                    Track request = new Track { Size = (uint)Marshal.SizeOf<Track>(), Flags = 0x12, Window = hwnd };
                    tracking = TrackMouseEvent(ref request);
                }
                // The OS still receives hover for Snap; only button activation is owned here.
                return DefSubclassProc(handle, message, wParam, lParam);
            }
            if (message == 0x02A2) { tracking = false; Visual(false, false); }
            if (message == 0x00A1 && wParam.ToInt64() == HitMaxButton)
            {
                Point point = Coordinates(lParam, false);
                Refresh();
                if (GetCapture() == IntPtr.Zero && input.Press(point.X, point.Y, window.IsActive))
                {
                    SetCapture(hwnd);
                    if (GetCapture() != hwnd) Cancel();
                    else Visual(true, true);
                }
                return IntPtr.Zero;
            }
            if (message == 0x00A3 && wParam.ToInt64() == HitMaxButton) { Cancel(); return IntPtr.Zero; }
            if (message == 0x0200 && input.OwnsPress)
            {
                bool inside = Inside(Coordinates(lParam, true));
                Visual(inside, input.OwnsPress && inside);
                return IntPtr.Zero;
            }
            if ((message == 0x0202 && input.OwnsPress) || (message == 0x00A2 && wParam.ToInt64() == HitMaxButton))
            {
                Point point = Coordinates(lParam, message == 0x0202);
                Refresh();
                bool owned = input.OwnsPress;
                bool invoke = input.Release(point.X, point.Y, window.IsActive, GetCapture() == hwnd);
                Visual(false, false);
                if (owned && GetCapture() == hwnd) ReleaseCapture();
                if (invoke) activate();
                return IntPtr.Zero;
            }
            if (message is 0x001F or 0x0215 || (message == 0x0006 && (wParam.ToInt64() & 0xffff) == 0) ||
                (message == 0x0018 && wParam == IntPtr.Zero)) Cancel();
            if (message is 0x02E0 or 0x0047 or 0x0005 or 0x007D)
            {
                Cancel();
                input.SetBounds(default);
                window.Dispatcher.BeginInvoke(Refresh);
            }
            return DefSubclassProc(handle, message, wParam, lParam);
        }

        private void StopTracking()
        {
            if (!tracking) return;
            Track request = new Track { Size = (uint)Marshal.SizeOf<Track>(), Flags = 0x80000012, Window = hwnd };
            TrackMouseEvent(ref request);
            tracking = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Cancel();
            input.SetBounds(default);
            StopTracking();
            button.LayoutUpdated -= Layout;
            button.IsVisibleChanged -= Availability;
            button.IsEnabledChanged -= Availability;
            window.IsVisibleChanged -= Availability;
            window.IsEnabledChanged -= Availability;
            window.LocationChanged -= Changed;
            window.SizeChanged -= Size;
            window.StateChanged -= Changed;
            window.Deactivated -= Deactivated;
            RemoveWindowSubclass(hwnd, callback, new UIntPtr(0x434150));
        }

        private delegate IntPtr Subclass(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Track { internal uint Size, Flags; internal IntPtr Window; internal uint HoverTime; }
        [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowSubclass(IntPtr hwnd, Subclass callback, UIntPtr id, UIntPtr data);
        [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RemoveWindowSubclass(IntPtr hwnd, Subclass callback, UIntPtr id);
        [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool TrackMouseEvent(ref Track request);
    }
}
