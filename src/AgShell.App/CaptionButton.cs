using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AgShell.App
{
    public sealed class CaptionButton : Button
    {
        public static readonly DependencyProperty HighContrastProperty = DependencyProperty.Register(nameof(HighContrast), typeof(bool), typeof(CaptionButton), new PropertyMetadata(false));
        public static readonly DependencyProperty HoverBackgroundProperty = DependencyProperty.Register(nameof(HoverBackground), typeof(Brush), typeof(CaptionButton));
        public static readonly DependencyProperty PressedBackgroundProperty = DependencyProperty.Register(nameof(PressedBackground), typeof(Brush), typeof(CaptionButton));
        public bool HighContrast { get => (bool)GetValue(HighContrastProperty); set => SetValue(HighContrastProperty, value); }
        public Brush HoverBackground { get => (Brush)GetValue(HoverBackgroundProperty); set => SetValue(HoverBackgroundProperty, value); }
        public Brush PressedBackground { get => (Brush)GetValue(PressedBackgroundProperty); set => SetValue(PressedBackgroundProperty, value); }
        public static readonly DependencyProperty NcHoverProperty = DependencyProperty.Register(nameof(NcHover), typeof(bool), typeof(CaptionButton), new PropertyMetadata(false));
        public static readonly DependencyProperty NcPressedProperty = DependencyProperty.Register(nameof(NcPressed), typeof(bool), typeof(CaptionButton), new PropertyMetadata(false));
        public bool NcHover { get => (bool)GetValue(NcHoverProperty); set => SetValue(NcHoverProperty, value); }
        public bool NcPressed { get => (bool)GetValue(NcPressedProperty); set => SetValue(NcPressedProperty, value); }

        protected override AutomationPeer OnCreateAutomationPeer() => new CaptionButtonAutomationPeer(this);

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount > 1) { e.Handled = true; return; }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (!e.IsRepeat) OnClick();
                return;
            }
            base.OnKeyDown(e);
        }

        private sealed class CaptionButtonAutomationPeer : ButtonAutomationPeer
        {
            public CaptionButtonAutomationPeer(CaptionButton owner) : base(owner) { }

            protected override List<AutomationPeer>? GetChildrenCore() => null;
        }
    }
}
