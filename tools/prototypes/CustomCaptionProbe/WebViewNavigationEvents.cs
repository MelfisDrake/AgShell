using System;
using Microsoft.Web.WebView2.Core;

namespace CustomCaptionProbe
{
    internal sealed class WebViewNavigationEvents : IFixtureNavigationEvents
    {
        public event Action<object, FixtureNavigationStart>? Starting;
        public event Action<object, FixtureNavigationSource>? SourceChanged;
        public event Action<object, FixtureNavigationComplete>? Completed;
        internal WebViewNavigationEvents(CoreWebView2 core, Func<bool> diagnosticEnabled, OwnNavigationDocument document)
        {
            core.NavigationStarting += (sender, e) =>
            {
                string? uri = e.Uri;
                FixtureNavigationStart data = new FixtureNavigationStart { Id = e.NavigationId,
                    Uri = FixtureNavigation.Classify(uri), ExpectedDocument = document.Matches(uri), Redirected = e.IsRedirected, Cancel = e.Cancel, SetCancel = value => e.Cancel = value };
                Starting?.Invoke(sender ?? this, data);
            };
            core.SourceChanged += (sender, e) => SourceChanged?.Invoke(sender ?? this,
                new FixtureNavigationSource(FixtureNavigation.Classify(core.Source), e.IsNewDocument));
            core.NavigationCompleted += (sender, e) =>
            {
                int? error = null;
                if (diagnosticEnabled()) { try { error = (int)e.WebErrorStatus; } catch (Exception) { } }
                Completed?.Invoke(sender ?? this, new FixtureNavigationComplete(e.NavigationId, e.IsSuccess,
                    FixtureNavigation.Classify(core.Source), error));
            };
        }
    }
}
