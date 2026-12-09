using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace CustomCaptionProbe
{
    public sealed class CaptionBridge : IDisposable
    {
        internal static readonly DependencyProperty UsesNcHoverProperty = DependencyProperty.RegisterAttached("UsesNcHover", typeof(bool), typeof(CaptionBridge), new PropertyMetadata(false));
        public static bool GetUsesNcHover(DependencyObject element) => (bool)element.GetValue(UsesNcHoverProperty);
        public static void SetUsesNcHover(DependencyObject element, bool value) => element.SetValue(UsesNcHoverProperty, value);
        internal static readonly DependencyProperty HoverProperty = DependencyProperty.RegisterAttached("Hover", typeof(bool), typeof(CaptionBridge), new PropertyMetadata(false));
        internal static readonly DependencyProperty PressedProperty = DependencyProperty.RegisterAttached("Pressed", typeof(bool), typeof(CaptionBridge), new PropertyMetadata(false));
        public static bool GetHover(DependencyObject element) => (bool)element.GetValue(HoverProperty);
        public static void SetHover(DependencyObject element, bool value) => element.SetValue(HoverProperty, value);
        public static bool GetPressed(DependencyObject element) => (bool)element.GetValue(PressedProperty);
        public static void SetPressed(DependencyObject element, bool value) => element.SetValue(PressedProperty, value);

        private const int HitMaxButton = 9;
        private readonly Window window;
        private readonly Button button;
        private readonly Action activate;
        private readonly Action<string> trace;
        private readonly Action<Exception> fail;
        private readonly Action<Exception> captureFailure;
        private readonly Subclass callback;
        private readonly IntPtr hwnd;
        private Rect rectangle = Rect.Empty;
        private bool down;
        private bool tracking;
        private bool disposed;
        internal bool OwnsPress => down;
        internal object Snapshot => new { valid = !rectangle.IsEmpty, x = rectangle.IsEmpty ? 0 : rectangle.X,
            y = rectangle.IsEmpty ? 0 : rectangle.Y, width = rectangle.IsEmpty ? 0 : rectangle.Width,
            height = rectangle.IsEmpty ? 0 : rectangle.Height, down, hover = GetHover(button), pressed = GetPressed(button) };

        internal CaptionBridge(Window window, Button button, Action activate, Action<string> trace, Action<Exception> fail, Action<Exception> captureFailure)
        {
            this.window = window;
            this.button = button;
            this.activate = activate;
            this.trace = trace;
            this.fail = fail;
            this.captureFailure = captureFailure;
            hwnd = new WindowInteropHelper(window).Handle;
            callback = Dispatch;
            if (!SetWindowSubclass(hwnd, callback, new UIntPtr(1), UIntPtr.Zero)) throw new InvalidOperationException("Caption subclass unavailable");
            button.LayoutUpdated += Layout;
            button.IsVisibleChanged += Availability;
            button.IsEnabledChanged += Availability;
            window.IsVisibleChanged += Availability;
            window.IsEnabledChanged += Availability;
            window.SizeChanged += Size;
            window.LocationChanged += Layout;
            window.StateChanged += State;
            window.Deactivated += Deactivate;
            SetUsesNcHover(button, true);
            Refresh();
        }

        private void Layout(object? sender, EventArgs e) => Refresh();
        private void Size(object sender, SizeChangedEventArgs e) => Refresh();
        private void Availability(object sender, DependencyPropertyChangedEventArgs e) => Refresh();
        private void State(object? sender, EventArgs e) { Cancel("state"); Refresh(); }
        private void Deactivate(object? sender, EventArgs e) => Cancel("deactivate");

        private void Refresh()
        {
            Rect next = Rect.Empty;
            HwndSource? source = PresentationSource.FromVisual(button) as HwndSource;
            if (!disposed && window.IsVisible && window.IsEnabled && window.WindowState != WindowState.Minimized &&
                button.IsVisible && button.IsEnabled && button.IsArrangeValid && button.IsMeasureValid &&
                button.ActualWidth > 0 && button.ActualHeight > 0 && source?.CompositionTarget != null)
            {
                Point start = button.PointToScreen(new Point(0, 0));
                Point end = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
                next = new Rect(start, end);
                Matrix device = source.CompositionTarget.TransformToDevice;
                Thickness border = WindowChrome.GetWindowChrome(window).ResizeBorderThickness;
                if (window.WindowState == WindowState.Normal)
                {
                    if (!GetWindowRect(hwnd, out NativeRect bounds)) { next = Rect.Empty; }
                    else
                    {
                        Rect interior = new Rect(bounds.Left + border.Left * device.M11, bounds.Top + border.Top * device.M22,
                            Math.Max(0, bounds.Right - bounds.Left - (border.Left + border.Right) * device.M11),
                            Math.Max(0, bounds.Bottom - bounds.Top - (border.Top + border.Bottom) * device.M22));
                        next.Intersect(interior);
                    }
                }
                if (next.Width <= 0 || next.Height <= 0) next = Rect.Empty;
            }
            if (next == rectangle) return;
            rectangle = next;
            if (rectangle.IsEmpty) StopTracking();
            Cancel("rect-change");
            trace("rect");
        }

        private bool Inside(Point point)
        {
            Refresh();
            return !rectangle.IsEmpty && point.X >= rectangle.Left && point.X < rectangle.Right && point.Y >= rectangle.Top && point.Y < rectangle.Bottom;
        }

        private void Visual(bool hover, bool pressed)
        {
            if (GetHover(button) == hover && GetPressed(button) == pressed) return;
            SetHover(button, hover);
            SetPressed(button, pressed);
            trace("visual");
        }

        private void Cancel(string reason)
        {
            bool owned = down;
            down = false;
            Visual(false, false);
            if (owned && GetCapture() == hwnd) ReleaseCapture();
            if (owned) trace("cancel-" + reason);
        }

        private static Point Coordinates(IntPtr value) => new Point(unchecked((short)value.ToInt64()), unchecked((short)(value.ToInt64() >> 16)));

        private IntPtr Dispatch(IntPtr handle, Message message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
        {
            try { return Process(handle, message, wParam, lParam); }
            catch (Exception exception)
            {
                // Never unwind managed exceptions through the native subclass callback.
                captureFailure(exception);
                down = false;
                try { if (GetCapture() == hwnd) ReleaseCapture(); } catch (Exception) { }
                try { window.Dispatcher.BeginInvoke(new Action(() => fail(exception))); } catch (InvalidOperationException) { }
                return IntPtr.Zero;
            }
        }

        private IntPtr Process(IntPtr handle, Message message, IntPtr wParam, IntPtr lParam)
        {
            if (message == Message.NcDestroy) { Dispose(); return DefSubclassProc(handle, message, wParam, lParam); }
            if (disposed) return DefSubclassProc(handle, message, wParam, lParam);
            if (message == Message.NcHitTest && Inside(Coordinates(lParam))) return new IntPtr(HitMaxButton);
            if (message == Message.NcMouseMove)
            {
                bool inside = wParam.ToInt64() == HitMaxButton && Inside(Coordinates(lParam));
                Visual(inside, down && inside);
                if (!tracking && inside)
                {
                    Track trackingRequest = new Track { Size = (uint)Marshal.SizeOf<Track>(), Flags = 0x12, Window = hwnd };
                    tracking = TrackMouseEvent(ref trackingRequest);
                    if (!tracking) Visual(false, false);
                }
                // Preserve the default OS hover/Snap route; only activation is owned here.
                return DefSubclassProc(handle, message, wParam, lParam);
            }
            if (message == Message.NcMouseLeave) { tracking = false; Visual(false, false); }
            if (message == Message.NcLeftDown && wParam.ToInt64() == HitMaxButton)
            {
                Cancel("new-press");
                if (Inside(Coordinates(lParam)) && window.IsActive)
                {
                    down = true;
                    SetCapture(hwnd);
                    if (GetCapture() != hwnd) Cancel("capture-failed");
                    else { Visual(true, true); trace("nc-down"); }
                }
                return IntPtr.Zero;
            }
            if (message == Message.NcLeftDoubleClick && wParam.ToInt64() == HitMaxButton) { Cancel("double-click"); return IntPtr.Zero; }
            if (message == Message.MouseLeave) Visual(false, false);
            if (message == Message.MouseMove)
            {
                Point point = Coordinates(lParam);
                NativePoint native = new NativePoint { X = (int)point.X, Y = (int)point.Y };
                bool mapped = ClientToScreen(hwnd, ref native);
                bool inside = mapped && Inside(new Point(native.X, native.Y));
                Visual(inside, down && inside);
                if (down) return IntPtr.Zero;
            }
            if ((message == Message.LeftUp && down) || (message == Message.NcLeftUp && wParam.ToInt64() == HitMaxButton))
            {
                Point point = Coordinates(lParam);
                bool mapped = true;
                if (message == Message.LeftUp)
                {
                    NativePoint native = new NativePoint { X = (int)point.X, Y = (int)point.Y };
                    mapped = ClientToScreen(hwnd, ref native);
                    point = new Point(native.X, native.Y);
                }
                bool inside = mapped && Inside(point);
                bool invoke = down && inside && window.IsActive && GetCapture() == hwnd;
                Cancel("release");
                trace(invoke ? "nc-release-inside" : "nc-release-cancel");
                if (invoke) activate();
                return IntPtr.Zero;
            }
            if (message == Message.SystemCommand) trace("os-system-command-" + (wParam.ToInt64() & 0xFFF0).ToString("X"));
            if (message == Message.CancelMode || message == Message.CaptureChanged || (message == Message.Activate && (wParam.ToInt64() & 0xFFFF) == 0) ||
                (message == Message.ShowWindow && wParam == IntPtr.Zero)) Cancel("os");
            if (message == Message.DpiChanged || message == Message.WindowPositionChanged || message == Message.Size)
            {
                rectangle = Rect.Empty;
                Cancel("geometry-message");
                window.Dispatcher.BeginInvoke(new Action(Refresh));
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
            rectangle = Rect.Empty;
            Cancel("dispose");
            StopTracking();
            button.LayoutUpdated -= Layout;
            button.IsVisibleChanged -= Availability;
            button.IsEnabledChanged -= Availability;
            window.IsVisibleChanged -= Availability;
            window.IsEnabledChanged -= Availability;
            window.SizeChanged -= Size;
            window.LocationChanged -= Layout;
            window.StateChanged -= State;
            window.Deactivated -= Deactivate;
            RemoveWindowSubclass(hwnd, callback, new UIntPtr(1));
        }

        private enum Message : uint
        {
            NcDestroy = 0x0082,
            NcHitTest = 0x0084,
            NcMouseMove = 0x00A0,
            NcMouseLeave = 0x02A2,
            NcLeftDown = 0x00A1,
            NcLeftDoubleClick = 0x00A3,
            MouseMove = 0x0200,
            MouseLeave = 0x02A3,
            LeftUp = 0x0202,
            NcLeftUp = 0x00A2,
            SystemCommand = 0x0112,
            CancelMode = 0x001F,
            CaptureChanged = 0x0215,
            Activate = 0x0006,
            ShowWindow = 0x0018,
            DpiChanged = 0x02E0,
            WindowPositionChanged = 0x0047,
            Size = 0x0005,
        }

        private delegate IntPtr Subclass(IntPtr hwnd, Message message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct Track { internal uint Size, Flags; internal IntPtr Window; internal uint HoverTime; }
        [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowSubclass(IntPtr hwnd, Subclass callback, UIntPtr id, UIntPtr data);
        [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RemoveWindowSubclass(IntPtr hwnd, Subclass callback, UIntPtr id);
        [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, Message message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetCapture();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool TrackMouseEvent(ref Track tracking);
    }
}
