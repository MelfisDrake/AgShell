using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgShell.Core;

namespace AgShell.App
{
    internal static class WebViewFailure
    {
        public static void Show(Window window, Func<Task> retry, Action close)
        {
            StackPanel content = new StackPanel { Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock
            {
                Text = Strings.T("Не удалось запустить WebView2. Повторите попытку или закройте окно."),
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 16),
            });
            Button retryButton = new Button { Content = Strings.T("Повторить попытку"), Margin = new Thickness(0, 0, 0, 8) };
            retryButton.Click += async (sender, args) => await retry();
            content.Children.Add(retryButton);
            Button closeButton = new Button { Content = Strings.T("Закрыть") };
            closeButton.Click += (sender, args) => close();
            content.Children.Add(closeButton);
            window.Content = content;
        }
    }
}
