using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using CustomCaptionProbe;

namespace CustomCaptionProbe.FailureChecks
{
    internal static class Program
    {
        private static int checks;
        private static void Require(bool condition) { checks++; if (!condition) throw new InvalidOperationException("Failure check " + checks); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void OriginalThrow() => throw new InvalidOperationException("WebView initialization rejected on calling thread");
        private static FailureSite Site(string operation) => new FailureSite("test", "Program.Main", operation);
        private static async Task Main(string[] args)
        {
            FixtureFailure diagnostics = new FixtureFailure(() => 123, () => null);
            Exception? original = null;
            try { diagnostics.Run(Site("outer"), () => diagnostics.Run(Site("inner"), OriginalThrow)); }
            catch (Exception exception) { original = exception; }
            Require(ReferenceEquals(original, diagnostics.Original));
            Require(diagnostics.First!.Site.Operation == "inner" && diagnostics.First.Site.Precision.Contains("UNKNOWN"));
            Require(diagnostics.First.Cause.Message == "WebView initialization rejected on calling thread");
            Require(diagnostics.First.Cause.ExceptionType == "System.InvalidOperationException" && diagnostics.First.Cause.HResult == original!.HResult);
            Require(diagnostics.First.Cause.ManagedFrames.Any(frame => frame.Method == "OriginalThrow"));
            Require(diagnostics.First.Context == null && diagnostics.First.CaptureQpc == 123);
            FixtureFailureRecord first = diagnostics.First;
            foreach (string operation in new[] { "Stop", "Dispose", "Trace", "writer" }) diagnostics.Capture(new IOException(operation), Site(operation));
            Require(ReferenceEquals(first, diagnostics.First) && ReferenceEquals(original, diagnostics.Original));
            int writes = 0;
            diagnostics.PersistTerminal(_ => { writes++; diagnostics.PersistTerminal(_ => writes++); throw new IOException("writer"); });
            diagnostics.PersistTerminal(_ => writes++);
            Require(writes == 1 && diagnostics.Persistence == "UNKNOWN" && ReferenceEquals(first, diagnostics.First));

            FixtureFailure asynchronous = new FixtureFailure(() => 124, () => null);
            Exception? asyncOriginal = null;
            async Task InnerBoundary()
            {
                FailureSite localSite = Site("async inner");
                try
                {
                    await Task.Yield();
                    asynchronous.Run(Site("unrelated successful callback"), () => { });
                    OriginalThrow();
                }
                catch (Exception exception) { asynchronous.Capture(exception, localSite); throw; }
            }
            async Task OuterBoundary()
            {
                FailureSite localSite = Site("async outer");
                try { await InnerBoundary(); }
                catch (Exception exception) { asynchronous.Capture(exception, localSite); throw; }
            }
            try { await OuterBoundary(); }
            catch (Exception exception) { asyncOriginal = exception; }
            Require(ReferenceEquals(asyncOriginal, asynchronous.Original) && asynchronous.First!.Site.Operation == "async inner");
            Require(asynchronous.First!.Cause.ManagedFrames.Any(frame => frame.Method == "OriginalThrow"));

            FixtureFailure? recursive = null;
            recursive = new FixtureFailure(() => { recursive!.Capture(new IOException("recursive"), Site("wrong")); return 125; }, () => throw new IOException("no context"));
            recursive.Capture(new InvalidOperationException("safe"), Site("correct"));
            Require(recursive.First!.Site.Operation == "correct" && recursive.First.Context == null);
            Exception nested = new InvalidOperationException("SDK initialization failed", new System.Runtime.InteropServices.COMException("Controller unavailable", -1));
            FixtureFailure sdk = new FixtureFailure(() => 126, () => new FailureContext(100, 10, new string('a', 64), 1, new FailureNavigation(1, 2, true, false), null, 7, 7));
            sdk.Capture(nested, Site("EnsureCoreWebView2Async"));
            Require(sdk.First!.InnerCauses.Single().Message == "Controller unavailable" && sdk.First.InnerCauses[0].HResult == -1);
            Require(sdk.First.Context!.Origin == 100);
            sdk.PersistTerminal(bytes => { Require(bytes.Length <= FixtureFailure.ByteLimit); using JsonDocument json = JsonDocument.Parse(bytes); Require(json.RootElement.GetProperty("Cause").GetProperty("Message").GetString() == "SDK initialization failed"); });
            Require(sdk.Persistence == "SAVED");

            string sensitive = "Useful SDK message https://example.invalid/a?token=secret \"C:\\private folder\\file.txt\" /home/private/file token=hidden ABCDEFGHIJKLMNOPQRSTUVWXYZ123456 ";
            sensitive += " password='two secret words' relative/private.txt .\\private.txt ";
            Exception chain = new IOException("last");
            for (int i = 0; i < 7; i++) chain = new InvalidOperationException(sensitive + new string('\u0001', 7000), chain);
            FixtureFailure bounded = new FixtureFailure(() => 127, () => null, _ => Enumerable.Range(0, 80).Select(i => new FailureFrame(i == 0 ? "Foreign" : "PresentationFramework", new string('<', 300), "Method")).ToArray());
            bounded.Capture(chain, Site("bounded"));
            Require(bounded.First!.InnerCauses.Length == 3 && bounded.First.InnerTruncated);
            Require(bounded.First.Cause.Redacted && bounded.First.Cause.Truncated && bounded.First.Cause.FramesFilteredOrTruncated);
            bounded.PersistTerminal(bytes =>
            {
                string json = Encoding.UTF8.GetString(bytes);
                Require(bytes.Length <= FixtureFailure.ByteLimit && json.Contains("Useful SDK message"));
                foreach (string forbidden in new[] { "example.invalid", "private folder", "/home/private", "hidden", "ABCDEFGHIJKLMNOPQRSTUVWXYZ123456", "Foreign", "two secret words", "relative", "private.txt" }) Require(!json.Contains(forbidden));
            });
            Require(bounded.Persistence == "SAVED");
            FixtureFailure brokenCollector = new FixtureFailure(() => throw new IOException(), () => null, _ => throw new IOException());
            brokenCollector.Capture(nested, Site("collector"));
            Require(ReferenceEquals(nested, brokenCollector.Original) && brokenCollector.First!.CaptureStatus == "UNKNOWN");

            int baseCalls = 0;
            FixtureFailure callback = new FixtureFailure(() => 128, () => null);
            GeometryClockContext geometryContext = new GeometryClockContext(100, 1000, new string('a', 64));
            NativeGeometryDiagnostics geometry = new NativeGeometryDiagnostics(geometryContext, () => 128,
                () => new GeometryLayoutState(1, false, true, true, null, null, null, 0),
                () => { Require(callback.Original != null); throw new IOException("late diagnostic failure"); });
            Exception? callbackOriginal = null;
            try
            {
                GeometryCallback.Run(geometry, "browser-position", () => callback.Run(Site("base.OnWindowPositionChanged"),
                    () => { baseCalls++; OriginalThrow(); }));
            }
            catch (Exception exception) { callbackOriginal = exception; }
            Require(baseCalls == 1 && ReferenceEquals(callback.Original, callbackOriginal));
            Require(callback.First!.Site.Operation == "base.OnWindowPositionChanged" && geometry.FirstFailure == "end:IOException");
            Require(callback.First.Cause.ManagedFrames.Any(frame => frame.Method == "OriginalThrow"));
            GeometryCallback.Run(null, "browser-position", () => callback.Run(Site("successful base"), () => baseCalls++));
            Require(baseCalls == 2 && ReferenceEquals(callback.Original, callbackOriginal));

            string source = File.ReadAllText(Path.Combine(args[0], "Program.cs"));
            Require(source.Contains("FailureSite site = new FailureSite(") && source.Contains("failures.Capture(exception, site);\n                if (trace.FirstFailure"));
            Require(source.Contains("e.Handled = true; fixture.Fail(e.Exception)"));
            Require(source.Contains("Trace(\"stop\");\n            if (options.Interactive") && source.Contains("domViewport?.Stop();\n            SaveDomViewport();\n            captions?.Dispose();"));
            Require(source.Contains("browser.Dispose();\n            window.Close();\n            witness.Close();"));
            Require(source.Contains("firstOriginalFixtureFailure = failures.First") && source.Contains("finally\n            {\n                failures.PersistTerminal"));
            string bridge = File.ReadAllText(Path.Combine(args[0], "CaptionBridge.cs"));
            Require(bridge.IndexOf("captureFailure(exception);", StringComparison.Ordinal) < bridge.IndexOf("down = false;\n                try", StringComparison.Ordinal));
            Require(bridge.Contains("new Action(() => fail(exception))") && bridge.Contains("catch (InvalidOperationException) { }\n                return IntPtr.Zero;"));
            string browserSource = File.ReadAllText(Path.Combine(args[0], "DiagnosticWebView.cs"));
            Require(browserSource.Contains("GeometryCallback.Run(Diagnostics,") && browserSource.Contains("else Failures.Run("));
            Require(browserSource.Contains("() => base.OnWindowPositionChanged(rcBoundingBox)"));
            Console.WriteLine(JsonSerializer.Serialize(new { result = "PASS", checks, runtime = "managed fake only", fixture = "NOTRUN", sourceLinkage = true, originalExample = diagnostics.First, sdkExample = sdk.First }));
        }
    }
}
