using System;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CustomCaptionProbe
{
    internal sealed record Options(string Directory, double Left, double Top, int Width, int Height, int Seconds, bool Capture, bool Interactive, GeometryClockContext? NativeDiagnostics = null, bool DomViewport = false)
    {
        internal static Options? Parse(string[] args)
        {
            if (args.Length == 0) return null;
            if ((args.Length != 8 && args.Length != 12 && args.Length != 13) || (args[0] != "--show" && args[0] != "--interactive" && args[0] != "--auto")) throw new ArgumentException("Only explicit --show, --interactive or --auto is accepted.");
            string folder = System.IO.Path.GetFullPath(args[1]);
            if (!System.IO.Path.IsPathFullyQualified(args[1]) || !System.IO.Directory.Exists(folder)) throw new ArgumentException("External run directory required.");
            double left = double.Parse(args[2], CultureInfo.InvariantCulture);
            double top = double.Parse(args[3], CultureInfo.InvariantCulture);
            int width = int.Parse(args[4], CultureInfo.InvariantCulture);
            int height = int.Parse(args[5], CultureInfo.InvariantCulture);
            int seconds = int.Parse(args[6], CultureInfo.InvariantCulture);
            if (!double.IsFinite(left) || !double.IsFinite(top) || width < 640 || width > 800 || height < 260 || height > 440 || seconds < 40 || seconds > (args[0] == "--auto" ? 170 : 45) || (args[7] != "capture" && args[7] != "no-capture")) throw new ArgumentException("Unsafe show bounds.");
            if (args[0] != "--show" && args[7] != "no-capture") throw new ArgumentException("Interactive capture is not supported.");
            GeometryClockContext? context = null;
            if (args.Length >= 12)
            {
                if (args[0] != "--auto" || args[8] != "--native-diagnostics" || args[7] != "no-capture") throw new ArgumentException("Explicit auto diagnostic context required");
                context = GeometryClockContext.Parse(args[9], args[10], args[11]);
                if (context.Frequency != Stopwatch.Frequency) throw new ArgumentException("Incompatible QPC frequency");
            }
            if (args.Length == 13 && args[12] != "--dom-viewport") throw new ArgumentException("Unknown DOM diagnostic option");
            return new Options(folder, left, top, width, height, seconds, args[7] == "capture", args[0] != "--show", context, args.Length == 13);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Options? options;
            try { options = Options.Parse(args); }
            catch (Exception) { return 2; }
            if (options == null) return 0;
            FixtureFailure failures = new FixtureFailure(Stopwatch.GetTimestamp, () => null);
            Application application = null!;
            Fixture fixture = null!;
            try
            {
                failures.Run(new FailureSite("initialization", "Program.Main", "Application constructor"),
                    () => application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown });
                failures.Run(new FailureSite("initialization", "Program.Main", "Fixture constructor"), () => fixture = new Fixture(options, failures));
            }
            catch (Exception)
            {
                failures.PersistTerminal(bytes => File.WriteAllBytes(System.IO.Path.Combine(options.Directory, "fixture-first-failure.json"), bytes));
                throw;
            }
            application.Startup += (_, _) => fixture.Start();
            application.DispatcherUnhandledException += (_, e) => { e.Handled = true; fixture.Fail(e.Exception); };
            return application.Run();
        }
    }

    internal sealed class Fixture
    {
        private readonly Options options;
        private readonly FixtureFailure failures;
        private readonly int ownUiThreadId = Environment.CurrentManagedThreadId;
        private readonly Window window;
        private readonly Window witness;
        private readonly Witness pattern = new Witness();
        private readonly Grid root = new Grid();
        private readonly Grid header = new Grid();
        private bool layoutQueued;
        private string? layoutErrorType;
        private readonly WebView2 browser;
        private readonly NativeGeometryDiagnostics? nativeDiagnostics;
        private readonly OwnPageNavigation ownPage = new OwnPageNavigation();
        private DomViewportCollector? domViewport;
        private bool domTriggered;
        private CoreWebView2? domCore;
        private long layoutGeneration;
        private readonly TextBlock title = new TextBlock { Margin = new Thickness(12, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly Button maximize;
        private readonly Button minimize;
        private readonly Button close;
        private readonly DispatcherTimer deadline = new DispatcherTimer();
        private IntPtr hwnd;
        private bool stopped;
        private bool complete;
        private HwndSource? source;
        private CaptionBridge? captions;
        private int minimizeCalls, maximizeCalls, restoreCalls, closeCalls;
        private readonly TracePersistence trace;
        private int traceCount => trace.Count;
        private readonly long traceOrigin = Stopwatch.GetTimestamp();
        private long activationCount, currentActivation;
        private Button? activationButton;
        private string activationRoute = "none";
        private string currentOperation = "none";
        private string failure = "Deadline before completion";
        private bool Russian => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        private string Text(string ru, string en) => Russian ? ru : en;

        internal Fixture(Options options, FixtureFailure failures)
        {
            this.options = options;
            this.failures = failures;
            failures.SetContext(() =>
            {
                DomPageState page = ownPage.State;
                return new FailureContext(options.NativeDiagnostics?.Origin, options.NativeDiagnostics?.Frequency,
                options.NativeDiagnostics?.Binding, options.NativeDiagnostics == null ? null : layoutGeneration,
                options.DomViewport ? new FailureNavigation(page.Generation, page.NavigationId, page.Own, page.Navigating) : null,
                null, ownUiThreadId, Environment.CurrentManagedThreadId);
            });
            browser = options.NativeDiagnostics == null ? new WebView2() : new DiagnosticWebView();
            if (browser is DiagnosticWebView diagnosticBrowser) diagnosticBrowser.Failures = failures;
            browser.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            trace = new TracePersistence(options.Directory);
            root.Background = new SolidColorBrush(Color.FromRgb(24, 24, 24)) { Opacity = 0.5 };
            witness = new Window { Title = "Custom caption witness", Left = options.Left, Top = options.Top,
                Width = options.Width + 24, Height = options.Height + 24, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Content = pattern };
            window = new Window { Title = "Custom caption probe", Left = options.Left + 12, Top = options.Top + 12,
                Width = options.Width, Height = options.Height, MinWidth = 640, Background = Brushes.Transparent,
                ShowActivated = false, ShowInTaskbar = options.Interactive, WindowStyle = WindowStyle.SingleBorderWindow, ResizeMode = ResizeMode.CanResize, Content = root };
            WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = 34, GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false, ResizeBorderThickness = new Thickness(6), CornerRadius = new CornerRadius(0) });
            ResourceDictionary resources = new ResourceDictionary { Source = new Uri("/CustomCaptionProbe;component/CaptionButton.xaml", UriKind.Relative) };
            window.Resources.MergedDictionaries.Add(resources);
            window.Resources["CaptionForeground"] = Brushes.White;
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            root.RowDefinitions.Add(new RowDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(title);
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
            Grid.SetColumn(buttons, 1);
            header.Children.Add(buttons);
            minimize = MakeButton("CaptionMinimize", Text("Свернуть", "Minimize"), "M 0,5 L 10,5", () => Operate("minimize"));
            maximize = MakeButton("CaptionMaximizeRestore", Text("Развернуть", "Maximize"), "M 0,0 L 10,0 10,10 0,10 Z", ToggleMaximize);
            close = MakeButton("CaptionClose", Text("Закрыть", "Close"), "M 0,0 L 10,10 M 10,0 L 0,10", () => Operate("close"));
            close.Tag = "Close";
            buttons.Children.Add(minimize);
            buttons.Children.Add(maximize);
            buttons.Children.Add(close);
            root.Children.Add(header);
            browser.Margin = new Thickness(6, 0, 6, 6);
            Grid.SetRow(browser, 1);
            root.Children.Add(browser);
            witness.SourceInitialized += (_, _) => Native.NoActivate(new WindowInteropHelper(witness).Handle);
            window.SourceInitialized += (_, _) =>
            {
                hwnd = new WindowInteropHelper(window).Handle;
                if (!options.Interactive) Native.NoActivate(hwnd);
                source = HwndSource.FromHwnd(hwnd);
                source.AddHook(CompositionMessage);
                captions = new CaptionBridge(window, maximize, () => Activate(maximize, ToggleMaximize, "nc"), Trace, Fail, exception => failures.Capture(exception, new FailureSite("callback", "CaptionBridge.Dispatch", "Process")));
            };
            window.StateChanged += (_, _) => { UpdateMaximize(); QueueLayout(); Trace("window-state"); };
            window.SizeChanged += (_, _) => QueueLayout();
            if (options.NativeDiagnostics != null)
            {
                nativeDiagnostics = new NativeGeometryDiagnostics(options.NativeDiagnostics, Stopwatch.GetTimestamp,
                    DiagnosticLayout, () => OwnHostGeometry.Read(browser.Handle, hwnd, Environment.ProcessId, new OwnHostNativeReader()));
                ((DiagnosticWebView)browser).Diagnostics = nativeDiagnostics;
            }
            if (options.DomViewport) domViewport = new DomViewportCollector(Stopwatch.GetTimestamp, DomContextNow, () => stopped || DomOwnControl.Stopped(options.Directory));
            window.Closed += (_, _) => Stop();
            witness.Closed += (_, _) => Stop();
        }

        private Button MakeButton(string id, string name, string geometry, Action action)
        {
            System.Windows.Shapes.Path glyph = new System.Windows.Shapes.Path { Data = Geometry.Parse(geometry), StrokeThickness = 1, Width = 10, Height = 10, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            glyph.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
            Button button = new Button { Style = (Style)window.FindResource("CaptionButton"), Content = glyph };
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, name);
            button.ToolTip = name;
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            button.MouseEnter += (_, _) => Trace("button-enter-" + id);
            button.MouseLeave += (_, _) => Trace("button-leave-" + id);
            button.IsEnabledChanged += (_, _) => Trace("button-enabled-" + id);
            button.GotKeyboardFocus += (_, _) => Trace("button-focus-" + id);
            button.LostKeyboardFocus += (_, _) => Trace("button-blur-" + id);
            button.Click += (_, _) =>
            {
                Diagnostic("click-handler-entry", button, "wpf", activationCount + 1);
                Activate(button, action, "wpf");
            };
            return button;
        }

        private void ToggleMaximize()
        {
            Diagnostic("toggle-maximize-entry");
            Operate(window.WindowState == WindowState.Maximized ? "restore" : "maximize");
        }

        private void Activate(Button button, Action action, string route)
        {
            long previousActivation = currentActivation;
            Button? previousButton = activationButton;
            string previousRoute = activationRoute;
            currentActivation = ++activationCount;
            activationButton = button;
            activationRoute = route;
            try
            {
                Diagnostic("activation-entry");
                if (stopped) { Diagnostic("activation-rejected", rejectReason: "stopped"); return; }
                if (!button.IsEnabled) { Diagnostic("activation-rejected", rejectReason: "disabled"); return; }
                if (!button.IsVisible) { Diagnostic("activation-rejected", rejectReason: "invisible"); return; }
                if (!window.IsEnabled) { Diagnostic("activation-rejected", rejectReason: "window-disabled"); return; }
                if (captions?.OwnsPress == true) { Diagnostic("activation-rejected", rejectReason: "owns-press"); return; }
                Diagnostic("activation-accepted");
                Trace("activate-" + route);
                action();
            }
            finally
            {
                currentActivation = previousActivation;
                activationButton = previousButton;
                activationRoute = previousRoute;
            }
        }

        private void Operate(string operation)
        {
            string previousOperation = currentOperation;
            currentOperation = operation;
            try
            {
                Diagnostic("operation-entry");
                if (stopped) { Diagnostic("operation-rejected", rejectReason: "stopped"); return; }
                switch (operation)
                {
                    case "minimize": minimizeCalls++; break;
                    case "maximize": maximizeCalls++; break;
                    case "restore": restoreCalls++; break;
                    case "close": closeCalls++; break;
                    default: throw new ArgumentException("Unknown operation");
                }
                Trace("system-command-" + operation);
                Diagnostic("system-command-dispatch");
                switch (operation)
                {
                    case "minimize": SystemCommands.MinimizeWindow(window); break;
                    case "maximize": SystemCommands.MaximizeWindow(window); break;
                    case "restore": SystemCommands.RestoreWindow(window); break;
                    case "close": SystemCommands.CloseWindow(window); break;
                }
                Diagnostic("system-command-returned");
            }
            finally { currentOperation = previousOperation; }
        }

        private void Diagnostic(string reason, Button? button = null, string? route = null, long? activation = null, string rejectReason = "none")
        {
            if (!options.Interactive || !trace.CanAppend) return;
            button ??= activationButton;
            WriteTrace(JsonSerializer.Serialize(new {
                sequence = traceCount + 1, diagnosticVersion = 1, reason,
                elapsedMs = Stopwatch.GetElapsedTime(traceOrigin).TotalMilliseconds,
                activationId = activation ?? currentActivation, buttonId = button == null ? "none" : AutomationProperties.GetAutomationId(button),
                route = route ?? activationRoute, operation = currentOperation, rejectReason,
                state = window.WindowState.ToString(), stopped, enabled = button?.IsEnabled, visible = button?.IsVisible,
                windowEnabled = window.IsEnabled, bridgeOwnsPress = captions?.OwnsPress == true,
                bridgePresent = captions != null, pressed = button?.IsPressed,
                minimizeCalls, maximizeCalls, restoreCalls, closeCalls }));
        }

        private static object ButtonSnapshot(Button button) => new { id = AutomationProperties.GetAutomationId(button),
            name = AutomationProperties.GetName(button), glyph = ((System.Windows.Shapes.Path)button.Content).Data.ToString(CultureInfo.InvariantCulture),
            enabled = button.IsEnabled, visible = button.IsVisible, hover = button.IsMouseOver,
            pressed = button.IsPressed, focused = button.IsKeyboardFocused };

        private void Trace(string reason)
        {
            if (!options.Interactive || !trace.CanAppend) return;
            WriteTrace(JsonSerializer.Serialize(new {
                    sequence = traceCount + 1, reason, elapsedMs = Stopwatch.GetElapsedTime(traceOrigin).TotalMilliseconds,
                    activationId = currentActivation, operation = currentOperation, stopped, state = window.WindowState.ToString(), active = window.IsActive,
                    rect = captions?.Snapshot, layout = LayoutSnapshot(), domLayoutGeneration = options.DomViewport ? (long?)layoutGeneration : null, minimizeCalls, maximizeCalls, restoreCalls, closeCalls,
                    buttons = new[] { ButtonSnapshot(minimize), ButtonSnapshot(maximize), ButtonSnapshot(close) } }));
        }

        private void WriteTrace(string record)
        {
            if (!trace.Append(record) && trace.FirstFailure != null) failure = "TraceWriteFailure";
        }

        private void QueueLayout()
        {
            if (stopped || layoutQueued || hwnd == IntPtr.Zero) return;
            layoutQueued = true;
            if (nativeDiagnostics != null) layoutGeneration++;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => GeometryCallback.Run(nativeDiagnostics, "fixture-layout", () =>
            {
                layoutQueued = false;
                if (stopped || window.WindowState == WindowState.Minimized) return;
                try
                {
                    LayoutFrame frame = LayoutNative.Read(hwnd);
                    ContentInsets inset = ContentGeometry.Calculate(frame.ClientScreen, frame.Work, frame.SimpleRegionScreen, frame.Dpi, window.WindowState == WindowState.Maximized);
                    root.Margin = new Thickness(inset.Left, inset.Top, inset.Right, inset.Bottom);
                    root.UpdateLayout();
                    layoutErrorType = null;
                }
                catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    layoutErrorType = exception.GetType().Name;
                }
                Trace("layout-arranged");
                if (domViewport != null && !domTriggered && !stopped && window.WindowState == WindowState.Maximized && maximizeCalls == 1)
                {
                    domTriggered = true;
                    _ = domViewport.Request(script => domCore!.ExecuteScriptAsync(script), SaveDomViewport);
                }
            })));
        }

        private DomContext DomContextNow() => new DomContext(options.NativeDiagnostics!, hwnd.ToInt64(), Environment.ProcessId,
            2, minimizeCalls + maximizeCalls + restoreCalls + closeCalls, layoutGeneration, window.WindowState.ToString(), ownPage.State,
            !layoutQueued && layoutErrorType == null && browser.IsMeasureValid && browser.IsArrangeValid && root.IsMeasureValid && root.IsArrangeValid,
            domCore != null && ReferenceEquals(domCore, browser.CoreWebView2) && domCore.Source == "about:blank",
            DomOwnControl.Read(options.Directory, options.NativeDiagnostics!.Binding), traceCount);

        private void SaveDomViewport() => domViewport?.Save(json =>
        {
            string target = System.IO.Path.Combine(options.Directory, "dom-viewport.json");
            File.WriteAllText(target + ".tmp", json);
            File.Move(target + ".tmp", target, true);
        });

        private GeometryLayoutState DiagnosticLayout()
        {
            DiagnosticBounds? viewport = null;
            if (browser.IsLoaded && PresentationSource.FromVisual(browser) != null)
            {
                Point first = browser.PointToScreen(new Point());
                Point last = browser.PointToScreen(new Point(browser.ActualWidth, browser.ActualHeight));
                viewport = new DiagnosticBounds(first.X, first.Y, last.X, last.Y);
            }
            Matrix? matrix = PresentationSource.FromVisual(browser)?.CompositionTarget?.TransformToDevice;
            return new GeometryLayoutState(layoutGeneration, layoutQueued, browser.IsMeasureValid,
                browser.IsArrangeValid, viewport, matrix?.M11 * 96, matrix?.M22 * 96, traceCount, root.IsMeasureValid, root.IsArrangeValid);
        }

        private object ElementLayout(string id, FrameworkElement element, LayoutFrame frame)
        {
            Point first = element.PointToScreen(new Point());
            Point last = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
            PixelBounds bounds = new PixelBounds(first.X, first.Y, last.X, last.Y);
            return new { id, arrangedScreen = bounds, visibleIntersection = bounds.Intersect(frame.Clip),
                layoutValid = element.IsArrangeValid && element.IsMeasureValid && bounds.Valid,
                element.IsVisible, fullyInsideClip = frame.Clip.Contains(bounds) };
        }

        private object LayoutSnapshot()
        {
            try
            {
                LayoutFrame frame = LayoutNative.Read(hwnd);
                ContentInsets expected = ContentGeometry.Calculate(frame.ClientScreen, frame.Work, frame.SimpleRegionScreen, frame.Dpi, window.WindowState == WindowState.Maximized);
                bool insetApplied = root.Margin == new Thickness(expected.Left, expected.Top, expected.Right, expected.Bottom);
                return new { version = 1, status = layoutErrorType == null && !layoutQueued && insetApplied && root.IsArrangeValid && root.IsMeasureValid ? "complete" : "UNKNOWN",
                    state = window.WindowState.ToString(), layoutErrorType, frame, insetDip = expected,
                    appliedInsetDip = new ContentInsets(root.Margin.Left, root.Margin.Top, root.Margin.Right, root.Margin.Bottom), insetApplied,
                    coordinateSpace = "screen-physical-pixels", visibilityScope = "layout and clip intersection only; occlusion and glyph pixels NOT measured",
                    elements = new[] { ElementLayout("Header", header, frame), ElementLayout("Viewport", browser, frame), ElementLayout("Content", root, frame),
                        ElementLayout("CaptionMinimize", minimize, frame), ElementLayout("CaptionMaximizeRestore", maximize, frame), ElementLayout("CaptionClose", close, frame),
                        ElementLayout("GlyphMinimize", (FrameworkElement)minimize.Content, frame), ElementLayout("GlyphMaximizeRestore", (FrameworkElement)maximize.Content, frame), ElementLayout("GlyphClose", (FrameworkElement)close.Content, frame) } };
            }
            catch (Exception exception) { return new { version = 1, status = "UNKNOWN", errorType = exception.GetType().Name }; }
        }

        private void UpdateMaximize()
        {
            bool restored = window.WindowState == WindowState.Maximized;
            string name = restored ? Text("Восстановить", "Restore") : Text("Развернуть", "Maximize");
            AutomationProperties.SetName(maximize, name);
            maximize.ToolTip = name;
            ((System.Windows.Shapes.Path)maximize.Content).Data = Geometry.Parse(restored
                ? "M 0,3 L 7,3 7,10 0,10 Z M 3,3 L 3,0 10,0 10,7 7,7" : "M 0,0 L 10,0 10,10 0,10 Z");
        }

        internal void Start() => failures.Run(new FailureSite("startup", "Fixture.Start", "deadline/plan/window show/RunCases dispatch"), StartCore);

        private void StartCore()
        {
            deadline.Interval = TimeSpan.FromSeconds(options.Seconds);
            deadline.Tick += (_, _) => { if (options.Interactive) complete = failure == ""; Stop(); };
            deadline.Start();
            File.WriteAllText(System.IO.Path.Combine(options.Directory, "plan.json"), JsonSerializer.Serialize(new { options.Left, options.Top, options.Width, options.Height, options.Seconds, options.Capture, options.Interactive, windowCount = 2 }));
            witness.Show();
            if (!options.Interactive) window.Owner = witness;
            window.Show();
            _ = RunCases();
        }

        private IntPtr CompositionMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0005 || message == 0x0047 || message == 0x02E0) QueueLayout();
            if (message == 0x031E) source?.Dispatcher.BeginInvoke(new Action(ApplyComposition));
            return IntPtr.Zero;
        }

        private void ApplyComposition()
        {
            if (stopped) return;
            source!.CompositionTarget.BackgroundColor = Colors.Transparent;
            object result = Native.InitializeAlpha(hwnd);
            File.WriteAllText(System.IO.Path.Combine(options.Directory, "composition.json"), JsonSerializer.Serialize(result));
        }

        private async Task RunCases()
        {
            FailureSite site = new FailureSite("startup", "Fixture.RunCases", "CoreWebView2Environment.CreateAsync");
            try
            {
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, System.IO.Path.Combine(options.Directory, "profile"));
                if (stopped) return;
                site = new FailureSite("startup", "Fixture.RunCases", "WebView2.EnsureCoreWebView2Async");
                await browser.EnsureCoreWebView2Async(environment);
                if (stopped) return;
                site = new FailureSite("startup", "Fixture.RunCases", "CoreWebView2 settings and navigation subscriptions");
                browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
                browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
                CoreWebView2 navigationCore = browser.CoreWebView2;
                Task<bool> navigationTask;
                FixtureNavigation? navigation = null;
                string navigationHtml = OwnNavigationDocument.Content;
                if (domViewport != null)
                {
                    domCore = navigationCore;
                    OwnNavigationDocument document = new OwnNavigationDocument();
                    navigationHtml = document.Html;
                    NavigationJournal journal = new NavigationJournal();
                    bool DiagnosticEnabled() => options.NativeDiagnostics != null && !stopped && journal.Count < NavigationJournal.EventLimit;
                    WebViewNavigationEvents events = new WebViewNavigationEvents(navigationCore, DiagnosticEnabled, document);
                    navigation = new FixtureNavigation(ownPage, navigationCore, events, record =>
                    {
                        if (!DiagnosticEnabled()) return;
                        journal.Add(record, json => File.WriteAllText(System.IO.Path.Combine(options.Directory, "navigation-events.json"), json));
                    }, options.NativeDiagnostics == null ? null : Stopwatch.GetTimestamp, options.NativeDiagnostics);
                    ownPage.Arm();
                    navigationTask = navigation.Completion;
                }
                else
                {
                    TaskCompletionSource<bool> unguardedNavigation = new TaskCompletionSource<bool>();
                    navigationCore.NavigationCompleted += (_, e) => unguardedNavigation.TrySetResult(e.IsSuccess);
                    navigationTask = unguardedNavigation.Task;
                }
                site = new FailureSite("startup", "Fixture.RunCases", "WebView2.NavigateToString");
                try { browser.NavigateToString(navigationHtml); }
                catch (Exception) { navigation?.InvocationFailed(); throw; }
                site = new FailureSite("startup", "Fixture.RunCases", "navigation.Task.WaitAsync / success predicate");
                if (!await navigationTask.WaitAsync(TimeSpan.FromSeconds(6)) || (navigation != null && (!navigation.Validated || !ReferenceEquals(navigationCore, browser.CoreWebView2))))
                {
                    site = new FailureSite("startup", "Fixture.RunCases", "navigation success predicate", "exact-own-throw: Navigation failed");
                    throw new InvalidOperationException("Navigation failed");
                }
                if (stopped) return;
                site = new FailureSite("startup", "Fixture.RunCases", "ApplyComposition");
                ApplyComposition();
                if (options.Interactive)
                {
                    site = new FailureSite("startup", "Fixture.RunCases", "interactive title / Trace ready");
                    title.Text = Text("Стенд кнопок — автозакрытие", "Caption fixture — auto close");
                    if (failure != "TraceWriteFailure") failure = "";
                    Trace("ready");
                    return;
                }
                site = new FailureSite("cases", "Fixture.RunCases", "noninteractive cases");
                for (int theme = 0; theme < 2; theme++)
                {
                    for (int level = 0; level < 3; level++)
                    {
                        double alpha = level / 2.0;
                        bool light = theme == 1;
                        root.Background = new SolidColorBrush(light ? Color.FromRgb(240, 240, 240) : Color.FromRgb(24, 24, 24)) { Opacity = alpha };
                        Brush foreground = light ? Brushes.Black : Brushes.White;
                        title.Foreground = foreground;
                        window.Resources["CaptionForeground"] = foreground;
                        string label = Text("Исследование captions", "Caption research") + $" / {(light ? "light" : "dark")} / alpha {alpha.ToString(CultureInfo.InvariantCulture)}";
                        title.Text = label;
                        await browser.ExecuteScriptAsync($"document.body.style.color='{(light ? "black" : "white")}';document.getElementById('label').textContent={JsonSerializer.Serialize(label)};");
                        for (int phase = 0; phase < 2; phase++)
                        {
                            if (stopped) return;
                            pattern.Phase = phase;
                            pattern.InvalidateVisual();
                            await Task.Delay(2300);
                            if (stopped) return;
                            string id = $"{theme}-{level}-{phase}";
                            if (options.Capture) Native.CaptureOwn(hwnd, new WindowInteropHelper(witness).Handle, System.IO.Path.Combine(options.Directory, id + ".png"));
                            File.WriteAllText(System.IO.Path.Combine(options.Directory, id + ".json"), JsonSerializer.Serialize(new { light, alpha, phase, captured = options.Capture }));
                        }
                    }
                }
                complete = true;
                Stop();
            }
            catch (Exception exception)
            {
                if (stopped) return;
                failures.Capture(exception, site);
                if (trace.FirstFailure == null) failure = exception.GetType().Name;
                Stop();
            }
        }

        internal void Fail(Exception exception)
        {
            failures.Capture(exception, new FailureSite("terminal", "Fixture.Fail", "dispatcher or bridge terminal boundary"));
            if (trace.FirstFailure == null) failure = exception.GetType().Name;
            Stop();
        }

        private void Stop()
        {
            if (stopped) return;
            try { failures.Run(new FailureSite("terminal", "Fixture.Stop", "Trace/cleanup/terminal writer/shutdown"), StopCore); }
            finally
            {
                failures.PersistTerminal(bytes => File.WriteAllBytes(System.IO.Path.Combine(options.Directory, "fixture-first-failure.json"), bytes));
            }
        }

        private void StopCore()
        {
            if (options.Interactive && failure == "") complete = true;
            Trace("stop");
            if (options.Interactive && failure != "") complete = false;
            stopped = true;
            deadline.Stop();
            domViewport?.Stop();
            SaveDomViewport();
            captions?.Dispose();
            source?.RemoveHook(CompositionMessage);
            if (nativeDiagnostics != null)
            {
                nativeDiagnostics.Save(json => File.WriteAllText(System.IO.Path.Combine(options.Directory, "native-host-geometry.json"), json));
                if (nativeDiagnostics.FirstFailure != null) { failure = "NativeDiagnosticWriteOrCaptureUNKNOWN"; complete = false; }
                ((DiagnosticWebView)browser).Diagnostics = null;
            }
            browser.Dispose();
            window.Close();
            witness.Close();
            File.WriteAllText(System.IO.Path.Combine(options.Directory, complete ? "completed.json" : "incomplete.json"),
                JsonSerializer.Serialize(new { complete, failure = complete ? null : failure, pid = Environment.ProcessId, minimizeCalls, maximizeCalls, restoreCalls, closeCalls, traceCount, traceTruncated = trace.Truncated, traceWriteFailure = trace.FirstFailure, traceFailureMetadata = trace.FailureMetadata, domPersistence = domViewport?.Persistence, domFirstCause = domViewport?.FirstCause, firstOriginalFixtureFailure = failures.First }));
            Application.Current.Shutdown(complete ? 0 : 1);
        }
    }

    internal sealed class Witness : FrameworkElement
    {
        internal int Phase { get; set; }
        protected override void OnRender(DrawingContext context)
        {
            for (int y = 0; y < ActualHeight; y += 16)
                for (int x = 0; x < ActualWidth; x += 16)
                    context.DrawRectangle(((x / 16 + y / 16 + Phase) & 1) == 0 ? Brushes.Black : Brushes.White, null, new Rect(x, y, 16, 16));
            context.DrawRectangle(Phase == 0 ? Brushes.Magenta : Brushes.Lime, null, new Rect(170, 0, 8, ActualHeight));
        }
    }
}
