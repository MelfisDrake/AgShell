using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace TransparencyProbe
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 6 && args[0] == "--show-caption-experiment")
            {
                CaptionExperiment.Run(args);
                return;
            }
            if (args.Length != 2 || !Path.IsPathFullyQualified(args[0])) return;
            Directory.CreateDirectory(args[0]);
            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Probe probe = new Probe(args[0], args[1]);
            app.DispatcherUnhandledException += (_, e) => { File.WriteAllText(Path.Combine(args[0], "error.txt"), e.Exception.ToString()); app.Shutdown(1); };
            probe.Start();
            app.Run();
        }
    }

    internal sealed class Pattern : FrameworkElement
    {
        public int Phase;
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
            for (int y = 0; y < ActualHeight; y += 32)
                for (int x = 0; x < ActualWidth; x += 32)
                {
                    bool alternate = ((x / 32 + y / 32 + Phase) & 1) == 0;
                    dc.DrawRectangle(alternate ? Brushes.White : Brushes.Black, null, new Rect(x, y, 32, 32));
                    dc.DrawRectangle(Phase == 0 ? Brushes.Magenta : Brushes.Lime, null, new Rect(x + 4, y + 4, 4, 4));
                }
        }
    }

    internal sealed class Probe
    {
        private readonly string folder;
        private readonly string renderer;
        private readonly Window witness;
        private readonly Pattern pattern = new Pattern();
        private readonly Window window;
        private readonly Grid root = new Grid();
        private readonly Border header = new Border();
        private readonly Border reserve = new Border();
        private readonly Menu menu = new Menu();
        private readonly Border edges = new Border { IsHitTestVisible = false };
        private readonly WindowChrome chrome = new WindowChrome { UseAeroCaptionButtons = true, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0) };
        private WebView2? child;
        private WebView2CompositionControl? composition;
        private CoreWebView2? core;
        private IntPtr hwnd;
        private IntPtr target;
        private int targetPid;
        private bool busy;
        private string last = "";
        private string mode = "compact";
        private string mechanism = "none";
        private double alpha = .5;
        private bool light;
        private bool fullscreen;
        private bool opaqueReserve = true;
        private bool captionFill;
        private Rect restore;
        private int blurHr, glassHr, backdropHr;

        public Probe(string folder, string renderer)
        {
            this.folder = folder;
            this.renderer = renderer;
            witness = new Window { Title = "Transparency witness", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight, Content = pattern, Topmost = true };
            window = new Window { Title = "Isolated transparency probe", Left = 220, Top = 180, Width = 920, Height = 600, MinWidth = 640,
                Background = Brushes.Transparent, Content = root, Topmost = true };
            if (renderer.Contains("layered", StringComparison.Ordinal)) { window.WindowStyle = WindowStyle.None; window.AllowsTransparency = true; }
            if (!renderer.Contains("layered", StringComparison.Ordinal) || renderer.Contains("chrome", StringComparison.Ordinal)) WindowChrome.SetWindowChrome(window, chrome);
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            root.RowDefinitions.Add(new RowDefinition());
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            header.Child = new TextBlock { Text = "WPF header — opaque foreground  ███████", FontSize = 16, Margin = new Thickness(16, 3, 0, 0) };
            top.Children.Add(header); Grid.SetColumn(reserve, 1); top.Children.Add(reserve); root.Children.Add(top);
            MenuItem item = new MenuItem { Header = "Probe menu" };
            item.Items.Add(new MenuItem { Header = "Local fixture action" }); menu.Items.Add(item);
            WindowChrome.SetIsHitTestVisibleInChrome(menu, true);
            Grid.SetRow(menu, 1); root.Children.Add(menu);
            Grid.SetRow(edges, 2); root.Children.Add(edges);
            window.SourceInitialized += (_, _) =>
            {
                hwnd = new WindowInteropHelper(window).Handle;
                target = hwnd; targetPid = Environment.ProcessId;
                HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (m == 0x31e) Apply();
                    return IntPtr.Zero;
                });
            };
            window.SizeChanged += (_, _) => { if (hwnd != IntPtr.Zero) Apply(); };
            window.StateChanged += (_, _) => { if (hwnd != IntPtr.Zero) Apply(); };
            window.Closed += (_, _) => Application.Current.Shutdown();
        }

        public void Start()
        {
            window.Loaded += async (_, _) => await Initialize();
            witness.Show(); window.Show();
        }

        private bool initialized;
        private async Task Initialize()
        {
            if (initialized) return;
            initialized = true;
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "profile"));
            if (renderer.StartsWith("composition", StringComparison.Ordinal))
            {
                composition = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.Transparent, Margin = new Thickness(6, 0, 6, 6) };
                Grid.SetRow(composition, 2); root.Children.Add(composition);
                await composition.EnsureCoreWebView2Async(env); core = composition.CoreWebView2;
            }
            else
            {
                child = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent, Margin = new Thickness(6, 0, 6, 6) };
                Grid.SetRow(child, 2); root.Children.Add(child);
                await child.EnsureCoreWebView2Async(env); core = child.CoreWebView2;
            }
            if (renderer.Contains("chrome", StringComparison.Ordinal))
            {
                Native.SetWindowLongPtr(hwnd, -16, new IntPtr(Native.GetStyle(hwnd) | 0x00CF0000));
                Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0027);
            }
            core.NavigateToString("<html><head><style>html,body{margin:0;background:transparent;color:white;font:20px monospace}#surface{position:fixed;inset:0;background:rgba(24,24,24,.5)}#sidebar{position:absolute;left:0;top:0;bottom:0;width:180px;background:rgba(255,255,255,.05)}#text{position:absolute;top:48px;left:220px}#solid{width:160px;height:24px;background:white}input{font:20px monospace;width:220px}</style></head><body><div id='surface'><div id='sidebar'>Sidebar</div><div id='text'>WebView foreground ███████<div id='solid'></div><br><input id='input' placeholder='Local input only'><button onclick='this.textContent=\"Clicked\"'>Click</button></div></div></body></html>");
            core.NavigationCompleted += (_, _) => Apply();
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += async (_, _) =>
            {
                string path = Path.Combine(folder, "command.json");
                if (busy || !File.Exists(path)) return;
                string json;
                try
                {
                    using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using StreamReader reader = new StreamReader(stream);
                    json = reader.ReadToEnd();
                }
                catch (IOException) { return; }
                if (json == last) return;
                last = json; busy = true;
                try { await Command(JsonDocument.Parse(json).RootElement); }
                catch (Exception e) { File.WriteAllText(Path.Combine(folder, "command-error.txt"), e.ToString()); }
                finally { busy = false; }
            };
            timer.Start();
            File.WriteAllText(Path.Combine(folder, "ready.json"), JsonSerializer.Serialize(new { pid = Environment.ProcessId, hwnd = hwnd.ToInt64(), browser = env.BrowserVersionString, renderer }));
        }

        private async Task Command(JsonElement c)
        {
            string id = c.GetProperty("id").GetString()!;
            string action = c.GetProperty("action").GetString()!;
            if (action == "close") { child?.Dispose(); composition?.Dispose(); witness.Close(); window.Close(); return; }
            if (action == "external")
            {
                targetPid = c.GetProperty("pid").GetInt32();
                target = Process.GetProcessById(targetPid).MainWindowHandle;
                Native.GetWindowThreadProcessId(target, out uint owner);
                if (owner != targetPid || target == IntPtr.Zero) throw new InvalidOperationException("Wrong external root");
                window.Hide(); Native.SetWindowPos(target, new IntPtr(-1), 220, 180, 920, 600, 0x0040);
            }
            if (action == "configure")
            {
                mode = c.GetProperty("mode").GetString()!; mechanism = c.GetProperty("mechanism").GetString()!;
                alpha = c.GetProperty("alpha").GetDouble(); light = c.GetProperty("light").GetBoolean();
                opaqueReserve = c.GetProperty("opaqueReserve").GetBoolean();
                captionFill = c.TryGetProperty("captionFill", out JsonElement fill) && fill.GetBoolean();
                Apply();
            }
            if (action == "pattern") { pattern.Phase = c.GetProperty("phase").GetInt32(); pattern.InvalidateVisual(); }
            if (action == "refresh-style")
            {
                window.WindowStyle = WindowStyle.None;
                window.WindowStyle = WindowStyle.SingleBorderWindow;
                Apply();
            }
            if (action == "hit-surface") root.Background = c.GetProperty("value").GetBoolean() ? new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) : Brushes.Transparent;
            if (action == "width") window.Width = c.GetProperty("width").GetDouble();
            if (action == "maximize") window.WindowState = c.GetProperty("value").GetBoolean() ? WindowState.Maximized : WindowState.Normal;
            if (action == "fullscreen")
            {
                fullscreen = c.GetProperty("value").GetBoolean();
                if (fullscreen)
                {
                    restore = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
                    window.WindowState = WindowState.Normal; window.WindowStyle = WindowStyle.None; window.ResizeMode = ResizeMode.NoResize;
                    window.Left = 0; window.Top = 0; window.Width = SystemParameters.PrimaryScreenWidth; window.Height = SystemParameters.PrimaryScreenHeight;
                }
                else { window.WindowStyle = renderer.Contains("layered", StringComparison.Ordinal) ? WindowStyle.None : WindowStyle.SingleBorderWindow; window.ResizeMode = ResizeMode.CanResize;
                    window.Left = restore.Left; window.Top = restore.Top; window.Width = restore.Width; window.Height = restore.Height; }
                Apply();
            }
            if (action == "inactive") { witness.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(witness).Handle); }
            if (action == "input")
            {
                ActivateTarget();
                if (c.TryGetProperty("x", out JsonElement x))
                {
                    Native.Point point = new Native.Point { X = x.GetInt32(), Y = c.GetProperty("y").GetInt32() };
                    if (Native.GetAncestor(Native.WindowFromPoint(point), 2) != target) throw new InvalidOperationException("Pointer root guard");
                    Native.SetCursorPos(point.X, point.Y);
                    Guard();
                    if (Native.GetAncestor(Native.WindowFromPoint(point), 2) != target) throw new InvalidOperationException("Pointer down root guard");
                    Native.SendMouse(2);
                    Guard();
                    if (Native.GetAncestor(Native.WindowFromPoint(point), 2) != target) throw new InvalidOperationException("Pointer up root guard");
                    Native.SendMouse(4);
                }
                else { ushort key = c.GetProperty("key").GetUInt16(); Guard(); Native.SendKey(key, false); Guard(); Native.SendKey(key, true); }
            }
            if (action == "chord")
            {
                ActivateTarget();
                List<ushort> keys = new List<ushort>();
                foreach (JsonElement value in c.GetProperty("keys").EnumerateArray()) keys.Add(value.GetUInt16());
                foreach (ushort key in keys) { Guard(); Native.SendKey(key, false); }
                keys.Reverse();
                foreach (ushort key in keys) { Guard(); Native.SendKey(key, true); }
            }
            if (action == "external-effect")
            {
                mechanism = c.GetProperty("mechanism").GetString()!;
                Effect(target);
            }
            if (action == "capture")
            {
                bool inactive = c.TryGetProperty("inactive", out JsonElement inactiveValue) && inactiveValue.GetBoolean();
                if (!inactive) ActivateTarget();
                await Task.Delay(300);
                Capture(id, inactive);
                if (core != null && target == hwnd) File.WriteAllText(Path.Combine(folder, id + "-dom.json"),
                    await core.ExecuteScriptAsync("({input:document.getElementById('input').value,button:document.querySelector('button').textContent})"));
            }
            await Task.Delay(250);
            File.WriteAllText(Path.Combine(folder, "done.json"), JsonSerializer.Serialize(new { id, action, rect = Native.Bounds(target), styles = Native.Styles(target) }));
        }

        private void Apply()
        {
            if (hwnd == IntPtr.Zero) return;
            window.Opacity = mechanism == "uniform" ? 0.5 : 1;
            double a = fullscreen ? 1 : alpha;
            Color color = light ? Color.FromRgb(240, 240, 240) : Color.FromRgb(24, 24, 24);
            Brush foreground = light ? Brushes.Black : Brushes.White;
            header.Background = new SolidColorBrush(color) { Opacity = a };
            ((TextBlock)header.Child).Foreground = foreground;
            reserve.Background = new SolidColorBrush(color) { Opacity = opaqueReserve ? 1 : a };
            menu.Background = new SolidColorBrush(color) { Opacity = a }; menu.Foreground = foreground;
            window.Background = fullscreen ? new SolidColorBrush(color) : Brushes.Transparent;
            Thickness inset = !fullscreen && window.WindowState == WindowState.Normal ? new Thickness(6, 0, 6, 6) : new Thickness(0);
            edges.BorderThickness = inset;
            edges.BorderBrush = new SolidColorBrush(color) { Opacity = a };
            if (child != null) child.Margin = inset;
            if (composition != null) composition.Margin = inset;
            root.RowDefinitions[0].Height = new GridLength(mode == "hidden" ? 3 : mode == "normal" ? 48 : 30);
            header.Child.Visibility = mode == "hidden" ? Visibility.Collapsed : Visibility.Visible;
            reserve.Visibility = mode == "hidden" || fullscreen ? Visibility.Collapsed : Visibility.Visible;
            double headerHeight = mode == "normal" ? 48 : mode == "hidden" ? 3 : 30;
            reserve.Margin = new Thickness(0, captionFill ? 0 : Math.Min(30, headerHeight), 0, 0);
            root.Margin = window.WindowState == WindowState.Maximized && !fullscreen ? new Thickness(8) : new Thickness(0);
            bool hiddenTop = mode == "hidden" && !fullscreen && window.WindowState == WindowState.Normal;
            chrome.NonClientFrameEdges = hiddenTop ? NonClientFrameEdges.Top : NonClientFrameEdges.None;
            chrome.CaptionHeight = fullscreen ? 0 : mode == "hidden" ? 3 : mode == "normal" ? 42 : 24;
            chrome.ResizeBorderThickness = fullscreen ? new Thickness(0) : new Thickness(6);
            chrome.GlassFrameThickness = new Thickness(0, fullscreen || mode == "hidden" ? 0 : mode == "normal" ? 48 : 30, 0, 0);
            HwndSource? source = HwndSource.FromHwnd(hwnd);
            if (source?.CompositionTarget != null) source.CompositionTarget.BackgroundColor = Colors.Transparent;
            Effect(hwnd);
            int dark = light ? 0 : 1; Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
            int caption = -1; Native.DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
            if (core != null)
            {
                string bg = light ? "240,240,240" : "24,24,24";
                _ = core.ExecuteScriptAsync($"document.getElementById('surface').style.background='rgba({bg},{a.ToString(System.Globalization.CultureInfo.InvariantCulture)})';document.body.style.color='{(light ? "black" : "white")}';");
            }
        }

        private void Effect(IntPtr handle)
        {
            int backdrop = mechanism == "mica" ? 2 : mechanism == "acrylic" ? 3 : 1;
            bool alphaPath = mechanism == "alpha";
            if (alphaPath) backdropHr = Native.DwmSetWindowAttribute(handle, 38, ref backdrop, 4);
            Native.Margins margins = mechanism == "glass-zero" ? new Native.Margins() : new Native.Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            glassHr = Native.DwmExtendFrameIntoClientArea(handle, ref margins);
            Native.Blur blur = new Native.Blur { Flags = 1, Enable = 1 };
            if (mechanism == "blur-api-region" || alphaPath) { blur.Flags |= 2; blur.Region = Native.CreateRectRgn(0, 0, -1, -1); }
            blurHr = alphaPath || mechanism.StartsWith("blur-api", StringComparison.Ordinal) ? Native.DwmEnableBlurBehindWindow(handle, ref blur) : 0;
            if (blur.Region != IntPtr.Zero) Native.DeleteObject(blur.Region);
            if (mechanism == "uniform")
            {
                Native.SetWindowLongPtr(handle, -20, new IntPtr(Native.GetExtendedStyle(handle) | 0x80000));
                Native.SetLayeredWindowAttributes(handle, 0, 128, 2);
            }
            backdropHr = alphaPath ? backdropHr : mechanism.StartsWith("blur-api", StringComparison.Ordinal) ? 0 : Native.DwmSetWindowAttribute(handle, 38, ref backdrop, 4);
        }

        private void ActivateTarget()
        {
            uint current = Native.GetCurrentThreadId();
            uint foreground = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
            uint owner = Native.GetWindowThreadProcessId(target, out _);
            try
            {
                if (foreground != current) Native.AttachThreadInput(current, foreground, true);
                if (owner != current && owner != foreground) Native.AttachThreadInput(current, owner, true);
                Native.BringWindowToTop(target);
                Native.SetForegroundWindow(target);
            }
            finally
            {
                if (owner != current && owner != foreground) Native.AttachThreadInput(current, owner, false);
                if (foreground != current) Native.AttachThreadInput(current, foreground, false);
            }
            Guard();
        }
        private void Guard()
        {
            IntPtr foreground = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(foreground, out uint pid);
            if (pid != targetPid || Native.GetAncestor(foreground, 2) != target) throw new InvalidOperationException("Exact foreground PID/root guard");
        }
        private void Capture(string id, bool inactive)
        {
            if (!inactive) Guard();
            else if (Native.GetForegroundWindow() != new WindowInteropHelper(witness).Handle) throw new InvalidOperationException("Inactive witness guard");
            if (!Native.SetWindowPos(target, new IntPtr(-1), 0, 0, 0, 0, 0x0013)) throw new InvalidOperationException("Capture z-order");
            Native.Rect actual = Native.Bounds(target);
            Native.Rect r = actual;
            Native.Rect w = Native.Bounds(new WindowInteropHelper(witness).Handle);
            r.Left = Math.Max(r.Left, w.Left); r.Top = Math.Max(r.Top, w.Top);
            r.Right = Math.Min(r.Right, w.Right); r.Bottom = Math.Min(r.Bottom, w.Bottom);
            Native.Point center = new Native.Point { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };
            IntPtr atCenter = Native.GetAncestor(Native.WindowFromPoint(center), 2);
            if (atCenter != target && atCenter != new WindowInteropHelper(witness).Handle) throw new InvalidOperationException("Capture occlusion guard");
            using System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
            Native.DwmFlush();
            using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr screen = Native.GetDC(IntPtr.Zero);
                IntPtr dest = graphics.GetHdc();
                try { if (!Native.BitBlt(dest, 0, 0, bitmap.Width, bitmap.Height, screen, r.Left, r.Top, 0x40CC0020)) throw new InvalidOperationException("Capture BitBlt"); }
                finally { graphics.ReleaseHdc(dest); Native.ReleaseDC(IntPtr.Zero, screen); }
            }
            bitmap.Save(Path.Combine(folder, id + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            File.WriteAllText(Path.Combine(folder, id + ".json"), JsonSerializer.Serialize(new { renderer, mode, mechanism, alpha, light, fullscreen, opaqueReserve, captionFill,
                phase = pattern.Phase, targetPid, hwnd = target.ToInt64(), rect = actual, captureRect = r, dpi = Native.GetDpiForWindow(target), styles = Native.Styles(target), caption = Native.Caption(target),
                children = Native.Children(target), blurHr, glassHr, backdropHr, inactive }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        }
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct Margins { public int Left, Right, Top, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct Blur { public int Flags, Enable; public IntPtr Region; public int Transition; }
        [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public InputUnion Data; }
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Keyboard; }
        [StructLayout(LayoutKind.Sequential)] private struct Mouse { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
        internal static void SendKey(ushort key, bool up) { Input[] input = { new Input { Type = 1, Data = new InputUnion { Keyboard = new Keyboard { Key = key, Flags = up ? 2u : 0u } } } }; if (SendInput(1, input, Marshal.SizeOf<Input>()) != 1) throw new InvalidOperationException("SendInput"); }
        internal static void SendMouse(uint flags) { Input[] input = { new Input { Type = 0, Data = new InputUnion { Mouse = new Mouse { Flags = flags } } } }; if (SendInput(1, input, Marshal.SizeOf<Input>()) != 1) throw new InvalidOperationException("SendInput"); }
        internal static Rect Bounds(IntPtr h) { GetWindowRect(h, out Rect r); return r; }
        internal static long GetStyle(IntPtr h) => GetWindowLongPtr(h, -16).ToInt64();
        internal static long GetExtendedStyle(IntPtr h) => GetWindowLongPtr(h, -20).ToInt64();
        internal static object Caption(IntPtr h)
        {
            int result = DwmGetWindowAttribute(h, 5, out Rect bounds, Marshal.SizeOf<Rect>());
            Rect window = Bounds(h);
            int x = window.Left + bounds.Right - 69, y = window.Top + 16;
            long hit = SendMessage(h, 0x84, IntPtr.Zero, new IntPtr((y << 16) | (x & 0xffff))).ToInt64();
            return new { result, bounds, maxHit = hit };
        }
        [DllImport("user32.dll")] internal static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
        [DllImport("user32.dll")] internal static extern bool SetLayeredWindowAttributes(IntPtr h, uint color, byte alpha, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int a, out Rect v, int size);
        internal static object Styles(IntPtr h) => new { style = GetWindowLongPtr(h, -16).ToInt64().ToString("X"), exStyle = GetWindowLongPtr(h, -20).ToInt64().ToString("X") };
        internal static List<object> Children(IntPtr root)
        {
            List<object> result = new List<object>();
            EnumChildWindows(root, (h, _) => { StringBuilder name = new StringBuilder(256); GetClassName(h, name, 256); GetWindowThreadProcessId(h, out uint pid); result.Add(new { hwnd = h.ToInt64(), pid, name = name.ToString(), rect = Bounds(h), styles = Styles(h) }); return true; }, IntPtr.Zero);
            return result;
        }
        private delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr root, EnumProc callback, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder name, int size);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] internal static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32.dll")] internal static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] internal static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] internal static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins margins);
        [DllImport("dwmapi.dll")] internal static extern int DwmEnableBlurBehindWindow(IntPtr h, ref Blur blur);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
        [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint op);
        [DllImport("gdi32.dll")] internal static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr o);
    }
}
