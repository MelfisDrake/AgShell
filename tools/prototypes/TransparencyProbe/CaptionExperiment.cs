using System;
using System.IO;
using System.Runtime.InteropServices;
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
    internal sealed class CaptionExperiment
    {
        private readonly string folder;
        private readonly string mechanism;
        private readonly Window witness;
        private readonly Window window;
        private readonly Grid root = new Grid();
        private readonly Pattern pattern = new Pattern();
        private readonly TextBlock title = new TextBlock { Text = "Opaque WPF foreground  █████", FontSize = 16, Margin = new Thickness(16, 5, 160, 0) };
        private readonly WebView2 browser = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent, Margin = new Thickness(6, 0, 6, 6) };
        private readonly WindowChrome chrome = new WindowChrome { UseAeroCaptionButtons = true, CaptionHeight = 24, GlassFrameThickness = new Thickness(0, 30, 0, 0), ResizeBorderThickness = new Thickness(6) };
        private IntPtr hwnd;
        private bool closed;
        private int backdropHr, glassHr, alphaHr, blurHr;

        internal static void Run(string[] args)
        {
            string directory = Path.GetFullPath(args[1]);
            if (!Path.IsPathFullyQualified(args[1]) || (args[2] != "alpha" && args[2] != "redirection")) throw new ArgumentException("Invalid caption experiment arguments");
            int left = int.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
            int top = int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
            int seconds = int.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture);
            if (seconds < 10 || seconds > 60) throw new ArgumentOutOfRangeException(nameof(seconds));
            Rect work = SystemParameters.WorkArea;
            if (!work.Contains(new Rect(left, top, 980, 680))) throw new ArgumentException("Witness must fit the primary work area");
            Directory.CreateDirectory(directory);
            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            CaptionExperiment experiment = new CaptionExperiment(directory, args[2], left, top);
            app.DispatcherUnhandledException += (_, e) =>
            {
                File.WriteAllText(Path.Combine(directory, "error.txt"), e.Exception.ToString());
                e.Handled = true;
                experiment.Close();
            };
            DispatcherTimer deadline = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            deadline.Tick += (_, _) => { deadline.Stop(); experiment.Close(); };
            deadline.Start();
            experiment.window.Loaded += async (_, _) => await experiment.Measure();
            experiment.witness.Show();
            experiment.window.Show();
            app.Run();
        }

        private CaptionExperiment(string folder, string mechanism, int left, int top)
        {
            this.folder = folder;
            this.mechanism = mechanism;
            witness = new Window { Title = "Caption alpha witness", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                Left = left, Top = top, Width = 980, Height = 680, Content = pattern, Topmost = true, ShowActivated = false, ShowInTaskbar = false };
            window = new Window { Title = "Caption alpha experiment", Left = left + 24, Top = top + 24, Width = 920, Height = 600,
                MinWidth = 640, Content = root, Background = Brushes.Transparent, Topmost = true, ShowActivated = false, ResizeMode = ResizeMode.CanResize };
            WindowChrome.SetWindowChrome(window, chrome);
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            root.RowDefinitions.Add(new RowDefinition());
            root.Children.Add(title);
            Grid.SetRow(browser, 1);
            root.Children.Add(browser);
            window.SourceInitialized += (_, _) =>
            {
                hwnd = new WindowInteropHelper(window).Handle;
                HwndSource source = HwndSource.FromHwnd(hwnd);
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
            };
            window.Closed += (_, _) => Close();
        }

        private void Close()
        {
            if (closed) return;
            closed = true;
            browser.Dispose();
            window.Close();
            witness.Close();
            File.WriteAllText(Path.Combine(folder, "closed.json"), JsonSerializer.Serialize(new { pid = Environment.ProcessId, time = DateTimeOffset.UtcNow }));
            Application.Current.Shutdown();
        }

        private void Effect()
        {
            int none = 1;
            backdropHr = Native.DwmSetWindowAttribute(hwnd, 38, ref none, 4);
            Native.Margins margins = new Native.Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            glassHr = Native.DwmExtendFrameIntoClientArea(hwnd, ref margins);
            if (mechanism == "redirection")
            {
                int enabled = 1;
                alphaHr = Native.DwmSetWindowAttribute(hwnd, 39, ref enabled, 4);
            }
            else
            {
                Native.Blur blur = new Native.Blur { Flags = 3, Enable = 1, Region = Native.CreateRectRgn(0, 0, -1, -1) };
                try { blurHr = Native.DwmEnableBlurBehindWindow(hwnd, ref blur); }
                finally { Native.DeleteObject(blur.Region); }
            }
        }

        private async Task Measure()
        {
            try
            {
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "profile"));
                if (closed) return;
                await browser.EnsureCoreWebView2Async(environment);
                if (closed) return;
                TaskCompletionSource<bool> navigation = new TaskCompletionSource<bool>();
                browser.CoreWebView2.NavigationCompleted += (_, e) => navigation.TrySetResult(e.IsSuccess);
                browser.NavigateToString("<html><body style='margin:0;background:transparent;color:white;font:20px monospace'><div style='margin:40px 220px'>Opaque WebView foreground<br><span style='display:block;background:white;width:120px;height:20px'></span><span style='display:block;background:black;width:120px;height:20px'></span></div></body></html>");
                if (!await navigation.Task.WaitAsync(TimeSpan.FromSeconds(10))) throw new InvalidOperationException("Navigation failed");
                if (closed) return;
                Effect();
                File.WriteAllText(Path.Combine(folder, "ready.json"), JsonSerializer.Serialize(new { pid = Environment.ProcessId, hwnd = hwnd.ToInt64(), mechanism, browser = environment.BrowserVersionString }));
                (string Name, double Alpha, bool Light, bool Normal, bool Redraw)[] cases =
                {
                    ("dark-half", .5, false, false, false),
                    ("dark-half-repaint", .5, false, false, true),
                    ("light-half-repaint", .5, true, false, true),
                    ("normal-half-repaint", .5, false, true, true),
                    ("dark-zero-repaint", 0, false, false, true),
                    ("dark-one-repaint", 1, false, false, true)
                };
                foreach ((string name, double alpha, bool light, bool normal, bool redraw) in cases)
                {
                    if (closed) return;
                    root.Background = new SolidColorBrush(light ? Color.FromRgb(240, 240, 240) : Color.FromRgb(24, 24, 24)) { Opacity = alpha };
                    title.Foreground = light ? Brushes.Black : Brushes.White;
                    root.RowDefinitions[0].Height = new GridLength(normal ? 48 : 30);
                    chrome.CaptionHeight = normal ? 42 : 24;
                    chrome.GlassFrameThickness = new Thickness(0, normal ? 48 : 30, 0, 0);
                    int dark = light ? 0 : 1;
                    Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                    await browser.CoreWebView2.ExecuteScriptAsync($"document.body.style.color='{(light ? "black" : "white")}'");
                    if (closed) return;
                    Effect();
                    for (int phase = 0; phase < 2; phase++)
                    {
                        pattern.Phase = phase;
                        pattern.InvalidateVisual();
                        await Task.Delay(500);
                        if (closed) return;
                        Native.DwmFlush();
                        bool repaintResult = false;
                        if (redraw)
                        {
                            repaintResult = RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0100 | 0x0400 | 0x0040);
                            await Task.Delay(250);
                            if (closed) return;
                        }
                        Capture(name + "-p" + phase, alpha, light, normal, redraw, repaintResult);
                    }
                }
                File.WriteAllText(Path.Combine(folder, "completed.json"), "{}");
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(folder, "error.txt"), e.ToString());
            }
            finally { Close(); }
        }

        private void Capture(string id, double alpha, bool light, bool normal, bool redraw, bool repaintResult)
        {
            Native.Rect rect = Native.Bounds(hwnd);
            Native.Rect backing = Native.Bounds(new WindowInteropHelper(witness).Handle);
            if (rect.Left < backing.Left || rect.Top < backing.Top || rect.Right > backing.Right || rect.Bottom > backing.Bottom)
                throw new InvalidOperationException("Test escaped witness; capture refused");
            IntPtr backingHwnd = new WindowInteropHelper(witness).Handle;
            VerifyBacking(rect, backingHwnd);
            Native.DwmFlush();
            using System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top);
            using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr screen = Native.GetDC(IntPtr.Zero);
                IntPtr destination = graphics.GetHdc();
                try
                {
                    if (!Native.BitBlt(destination, 0, 0, bitmap.Width, bitmap.Height, screen, rect.Left, rect.Top, 0x40CC0020)) throw new InvalidOperationException("BitBlt failed");
                }
                finally { graphics.ReleaseHdc(destination); Native.ReleaseDC(IntPtr.Zero, screen); }
            }
            bitmap.Save(Path.Combine(folder, id + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            File.WriteAllText(Path.Combine(folder, id + ".json"), JsonSerializer.Serialize(new
            {
                mechanism, alpha, light, normal, redraw, repaintResult, phase = pattern.Phase, rect, backing,
                hwnd = hwnd.ToInt64(), pid = Environment.ProcessId, foreground = Native.GetForegroundWindow().ToInt64(),
                active = Native.GetAncestor(Native.GetForegroundWindow(), 2) == hwnd,
                dpi = Native.GetDpiForWindow(hwnd), caption = CaptionBounds(), styles = Native.Styles(hwnd),
                children = Native.Children(hwnd), backdropHr, glassHr, alphaHr, blurHr
            }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        }

        private object CaptionBounds()
        {
            int result = DwmGetWindowAttribute(hwnd, 5, out Native.Rect bounds, Marshal.SizeOf<Native.Rect>());
            return new { result, bounds };
        }

        private void VerifyBacking(Native.Rect rect, IntPtr backingHwnd)
        {
            IntPtr current = GetTopWindow(IntPtr.Zero);
            bool testAboveWitness = false;
            for (int count = 0; current != IntPtr.Zero && count < 4096; count++)
            {
                if (current == hwnd) testAboveWitness = true;
                if (current == backingHwnd)
                {
                    if (!testAboveWitness) throw new InvalidOperationException("Test is below witness; capture refused");
                    return;
                }
                if (current != hwnd && IsWindowVisible(current))
                {
                    int hr = DwmGetWindowAttribute(current, 14, out int cloaked, 4);
                    if (!Native.GetWindowRect(current, out Native.Rect other)) throw new InvalidOperationException("Window geometry unavailable; capture refused");
                    if ((hr != 0 || cloaked == 0) && other.Left < rect.Right && other.Right > rect.Left && other.Top < rect.Bottom && other.Bottom > rect.Top)
                        throw new InvalidOperationException("Foreign window above witness intersects capture; capture refused");
                }
                current = GetWindow(current, 2);
            }
            throw new InvalidOperationException("Witness missing from z-order; capture refused");
        }

        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out Native.Rect value, int size);
    }
}
