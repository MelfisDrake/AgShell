using System.Windows;
using Microsoft.Web.WebView2.Wpf;

namespace CustomCaptionProbe
{
    internal sealed class DiagnosticWebView : WebView2
    {
        internal FixtureFailure? Failures { get; set; }
        internal NativeGeometryDiagnostics? Diagnostics { get; set; }
        protected override void OnWindowPositionChanged(Rect rcBoundingBox)
        {
            GeometryCallback.Run(Diagnostics, "browser-position", () =>
            {
                if (Failures == null) base.OnWindowPositionChanged(rcBoundingBox);
                else Failures.Run(new FailureSite("callback", "DiagnosticWebView.OnWindowPositionChanged", "base.OnWindowPositionChanged"),
                    () => base.OnWindowPositionChanged(rcBoundingBox));
            });
        }
    }
}
