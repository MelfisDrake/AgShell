using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;
using AgShell.Core;

namespace AgShell.App
{
    public partial class MainWindow
    {
        private CaptionBridge? captionBridge;
        private readonly CaptionShortcutKeys captionKeys = new CaptionShortcutKeys();
        private CaptionActions captionActions = null!;

        private void InitCaption()
        {
            captionActions = new CaptionActions(action => IsEnabled && IsVisible && captionButtons.IsVisible && WindowState != WindowState.Minimized &&
                (action != CaptionAction.MaximizeRestore || captionMaximize.IsEnabled),
                () => captionBridge?.OwnsPress == true, () => SetMinimized(true), ToggleZoom, Close);
            captionButtons.GotKeyboardFocus += (_, _) => PostCaptionFocus();
            captionButtons.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, PostCaptionFocus);
            Activated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, PostCaptionFocus);
            captionMinimize.Click += (_, _) => captionActions.Invoke(CaptionAction.Minimize);
            captionMaximize.Click += (_, _) => captionActions.Invoke(CaptionAction.MaximizeRestore);
            captionClose.Click += (_, _) => captionActions.Invoke(CaptionAction.Close);
            SourceInitialized += (_, _) =>
            {
                captionBridge = new CaptionBridge(this, captionMaximize, () => captionActions.Invoke(CaptionAction.MaximizeRestore));
                ComponentDispatcher.ThreadFilterMessage += CaptionKeyMessage;
            };
            Closed += (_, _) => { ComponentDispatcher.ThreadFilterMessage -= CaptionKeyMessage; captionBridge?.Dispose(); captionBridge = null; };
        }

        private void CaptionKeyMessage(ref MSG message, ref bool handled)
        {
            if (handled || message.message is not (0x0100 or 0x0101 or 0x0104 or 0x0105)) return;
            handled = captionKeys.Route(message.message, message.wParam.ToInt32(), message.lParam.ToInt64(),
                message.hwnd == new WindowInteropHelper(this).Handle && IsActive && captionButtons.IsKeyboardFocusWithin, UiActionsEnabled,
                ToolbarKeyDown(0x11), ToolbarKeyDown(0x12), ToolbarKeyDown(0x5b) || ToolbarKeyDown(0x5c), ToolbarKeyDown(0x10), Post);
        }

        private void PostCaptionFocus()
        {
            if (IsActive) Post(new { type = "captionFocus", value = captionButtons.IsKeyboardFocusWithin });
        }

        private void SyncCaption()
        {
            captionButtons.Visibility = settings.EffectiveToolbarMode == "hidden" || stateBeforeFullscreen is not null ? Visibility.Collapsed : Visibility.Visible;
            CaptionLabel(captionMinimize, Strings.T("Свернуть окно"));
            CaptionLabel(captionMaximize, WindowState == WindowState.Maximized ? Strings.T("Восстановить окно") : Strings.T("Развернуть окно"));
            CaptionLabel(captionClose, Strings.T("Закрыть окно"));
            captionMaximize.IsEnabled = ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
            captionMaximize.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            captionBridge?.Refresh();
        }

        private static void CaptionLabel(CaptionButton button, string text)
        {
            button.ToolTip = text;
            AutomationProperties.SetName(button, text);
        }
    }
}
