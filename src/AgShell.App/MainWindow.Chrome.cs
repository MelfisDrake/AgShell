using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App
{
    public partial class MainWindow
    {
        private readonly WindowChrome chrome = new WindowChrome
        {
            ResizeBorderThickness = new Thickness(6),
            UseAeroCaptionButtons = false,
            CornerRadius = new CornerRadius(0),
        };
        private TitlebarComposition chromeIdentity = new TitlebarComposition("", null, "", "");
        private bool requestedNativeTopPolicy;

        private void InitChrome()
        {
            WindowChrome.SetWindowChrome(this, chrome);
            HwndSource? chromeSource = null;
            SourceInitialized += (_, _) =>
            {
                chromeSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                chromeSource?.AddHook(ChromeMessage);
                SyncChromeIdentity();
            };
            Closed += (_, _) => chromeSource?.RemoveHook(ChromeMessage);
            InitToolbar();
            InitCaption();
            Activated += (_, _) => PaintTitleBar();
            Deactivated += (_, _) => PaintTitleBar();
            SizeChanged += (_, _) => UpdateChromeGeometry();
            StateChanged += (_, _) => { UpdateChromeGeometry(); PaintTitleBar(); };
        }

        private IntPtr ChromeMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0085 && PaintTranslucentNativeTop(hwnd)) handled = true;
            if (message is 0x02e0 or 0x031e)
            {
                Dispatcher.BeginInvoke(() => { UpdateChromeGeometry(); PaintTitleBar(); });
            }
            return IntPtr.Zero;
        }

        private void SyncChromeIdentity()
        {
            Session? session = model.SelectedSessionId is Guid id ? model.FindSession(id) : null;
            chromeIdentity = TitlebarComposition.Compose(session, session is null ? null : model.FindWorkspaceOf(session.Id), entry.CustomName, settings);
            if (model.Dashboard is not null && !model.Zoomed && settings.EffectiveToolbarMode != "hidden")
            {
                chromeIdentity = new TitlebarComposition(Strings.T("Дашборд") + (entry.CustomName is string name ? " — " + name : ""), null, "", "");
            }
            identityLayout.SetValue(TextElement.FontSizeProperty, settings.EffectiveInterfaceFontSize);
            identityTitle.Text = chromeIdentity.Title;
            identityContext.Text = chromeIdentity.Tail;
            identitySubtitle.Text = chromeIdentity.Subtitle;
            identitySubtitle.Visibility = chromeIdentity.Subtitle.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            PaintChrome();
            UpdateChromeGeometry();
        }

        private void PaintChrome()
        {
            if (theme is null) return;
            SystemPalette? palette = Library.Appearance.Snapshot.Palette;
            Brush foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette?.WindowText ?? theme.Foreground));
            identityBackground.Background = Brushes.Transparent;
            Color line = ((SolidColorBrush)foreground).Color;
            line.A = 64;
            identityBackground.BorderBrush = new SolidColorBrush(line);
            captionBorder.BorderBrush = identityBackground.BorderBrush;
            Thickness border = new Thickness(0, 0, 0, settings.EffectiveToolbarMode == "hidden" ? 0 : 1);
            identityBackground.BorderThickness = border;
            captionBorder.BorderThickness = border;
            captionBorder.Background = Brushes.Transparent;
            resizeEdgePaint.BorderBrush = Brushes.Transparent;
            foreach (CaptionButton button in new[] { captionMinimize, captionMaximize, captionClose })
            {
                button.SetCurrentValue(ForegroundProperty, foreground);
                button.HighContrast = palette is not null;
                button.HoverBackground = palette is not null ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette.Highlight)) : new SolidColorBrush(Color.FromArgb(32, 128, 128, 128));
                button.PressedBackground = palette is not null ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette.Highlight)) : new SolidColorBrush(Color.FromArgb(64, 128, 128, 128));
            }
            foreach (TextBlock text in new[] { identityTitle, identityHost, identityContext, identitySubtitle })
            {
                text.Foreground = foreground;
            }
        }

        private void UpdateChromeGeometry()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            bool fullscreen = stateBeforeFullscreen is not null;
            bool visible = settings.EffectiveToolbarMode != "hidden";
            double height = visible ? Math.Max(settings.EffectiveToolbarMode == "normal" ? 48 : 30,
                SystemParameters.WindowCaptionHeight + SystemParameters.ResizeFrameHorizontalBorderHeight) : 3;
            chromeRow.Height = new GridLength(height);
            identityLayout.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            bool nativeTop = !visible && !fullscreen && WindowState == WindowState.Normal;
            chrome.NonClientFrameEdges = nativeTop ? NonClientFrameEdges.Top : NonClientFrameEdges.None;
            double topResize = nativeTop ? SystemParameters.WindowResizeBorderThickness.Top : !visible || fullscreen ? 0 : 6;
            chrome.ResizeBorderThickness = fullscreen ? new Thickness(0) : new Thickness(6, topResize, 6, 6);
            chrome.GlassFrameThickness = new Thickness(0);
            SyncCaption();
            uint dpi = ChromeGetDpiForWindow(handle);
            double scale = dpi / 96.0;
            captionButtons.Margin = new Thickness(0, !fullscreen && WindowState == WindowState.Normal ? 6 : 0, !fullscreen && WindowState == WindowState.Normal ? 6 : 0, 0);
            captionButtons.Measure(new Size(double.PositiveInfinity, height));
            double reserve = visible && !fullscreen ? (captionButtons.IsArrangeValid && captionButtons.ActualWidth > 0 ? captionButtons.ActualWidth + captionButtons.Margin.Right : captionButtons.DesiredSize.Width) : 0;
            if (WindowState == WindowState.Maximized && !fullscreen)
            {
                double horizontal = (ChromeGetSystemMetricsForDpi(32, dpi) + ChromeGetSystemMetricsForDpi(92, dpi)) / scale;
                double vertical = (ChromeGetSystemMetricsForDpi(33, dpi) + ChromeGetSystemMetricsForDpi(92, dpi)) / scale;
                chromeFrame.Margin = new Thickness(horizontal, vertical, horizontal, vertical);
            }
            else chromeFrame.Margin = new Thickness(0);
            ChromeGetWindowRect(handle, out ChromeRect rect);
            ChromePoint origin = new ChromePoint();
            ChromeClientToScreen(handle, ref origin);
            double offset = (origin.Y - rect.Top) / scale;
            chrome.CaptionHeight = fullscreen ? 0 : Math.Max(0, height + chromeFrame.Margin.Top + offset - topResize);
            // A child HWND takes hit tests before WindowChrome; leave the normal window's resize edges in WPF.
            Thickness contentInset = !fullscreen && WindowState == WindowState.Normal ? new Thickness(6, 0, 6, 6) : new Thickness(0);
            resizeEdgePaint.BorderThickness = contentInset;
            webView.Margin = contentInset;
            pageLayer.Margin = contentInset;
            double available = Math.Max(0, ActualWidth - chromeFrame.Margin.Left - chromeFrame.Margin.Right - reserve - 24);
            chromeActions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            available = Math.Max(0, available - chromeActions.DesiredSize.Width);
            double leading = sidebar.Visible && !model.Zoomed && model.Dashboard is null && available - sidebar.Width - contentInset.Left >= 100 ? sidebar.Width + contentInset.Left : 0;
            double sidebarButtonWidth = chromeSidebarHost.Children.Count > 0 ? 28 : 0;
            identityLeading.Width = new GridLength(Math.Max(leading, sidebarButtonWidth));
            chromeSidebarHost.HorizontalAlignment = leading > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            available -= Math.Max(leading, sidebarButtonWidth);
            double hostWidth = Math.Min(240, available * 0.4);
            identityHost.MaxWidth = Math.Max(0, hostWidth - 18);
            identityHostGroup.Visibility = chromeIdentity.Host is null ? Visibility.Collapsed : Visibility.Visible;
            identityHost.Text = MiddleHost(chromeIdentity.Host, Math.Max(0, hostWidth - 18));
            identityHostGroup.Margin = new Thickness(chromeIdentity.Host is null || chromeIdentity.Title.Length == 0 ? 0 : 6, 0, 0, 0);
            identityHostGroup.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            identityTitle.MaxWidth = Math.Max(0, available - identityHostGroup.DesiredSize.Width);
            PaintNativeTopFrame(handle);
        }

        private void PaintNativeTopFrame(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            bool nativeTop = chrome.NonClientFrameEdges == NonClientFrameEdges.Top;
            if (!nativeTop && !requestedNativeTopPolicy) return;
            // Re-enter window-style policy before Enabled to refresh an already retained native edge.
            if (nativeTop)
            {
                int stylePolicy = 0;
                int styleResult = DwmSetWindowAttribute(handle, 2, ref stylePolicy, sizeof(int));
                if (styleResult >= 0) requestedNativeTopPolicy = false;
                else Log.Notice("WindowChrome", $"Native frame style policy request failed: 0x{styleResult:X8}");
            }
            int policy = nativeTop ? 2 : 0;
            int result = DwmSetWindowAttribute(handle, 2, ref policy, sizeof(int));
            if (result >= 0) requestedNativeTopPolicy = nativeTop;
            else Log.Notice("WindowChrome", $"Native frame policy request failed: 0x{result:X8}");
            // RDW_INVALIDATE | RDW_NOCHILDREN | RDW_FRAME; the child WebView keeps its own painting.
            if (nativeTop && !ChromeRedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, 0x441))
                Log.Notice("WindowChrome", "Native frame redraw request failed");
            FinishCaptionPainting(handle, ChromeAppearance);
        }

        private string MiddleHost(string? host, double width)
        {
            if (host is null) return "";
            string text = host;
            int[] characters = StringInfo.ParseCombiningCharacters(host);
            for (int count = characters.Length; count > 1; count--)
            {
                FormattedText measured = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(identityHost.FontFamily, identityHost.FontStyle, identityHost.FontWeight, identityHost.FontStretch),
                    identityHost.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                if (measured.Width <= width) return text;
                int left = count / 2;
                int right = (count - 1) / 2;
                text = host[..characters[left]] + "…" + (right == 0 ? "" : host[characters[characters.Length - right]..]);
            }
            return "…";
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ChromeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ChromePoint { public int X, Y; }
        [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        private static extern uint ChromeGetDpiForWindow(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetSystemMetricsForDpi")]
        private static extern int ChromeGetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll", EntryPoint = "GetWindowRect")]
        private static extern bool ChromeGetWindowRect(IntPtr window, out ChromeRect rect);
        [DllImport("user32.dll", EntryPoint = "ClientToScreen")]
        private static extern bool ChromeClientToScreen(IntPtr window, ref ChromePoint point);
        [DllImport("user32.dll", EntryPoint = "RedrawWindow")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChromeRedrawWindow(IntPtr window, IntPtr update, IntPtr region, uint flags);
    }
}
