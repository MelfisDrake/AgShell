using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CustomCaptionProbe
{
    internal sealed record FailureSite(string Stage, string Callsite, string Operation, string Precision = "local-catch-boundary; throw site UNKNOWN");
    internal sealed record FailureNavigation(long Generation, ulong NavigationId, bool Own, bool Navigating);
    internal sealed record FailureContext(long? Origin, long? Frequency, string? Binding, long? LayoutGeneration,
        FailureNavigation? Navigation, string? State, int? OwnUiThreadId, int CurrentManagedThreadId);
    internal sealed record FailureFrame(string Assembly, string Type, string Method);
    internal sealed record FailureCause(string ExceptionType, int HResult, string Message, bool Redacted, bool Truncated,
        FailureFrame[] ManagedFrames, bool FramesFilteredOrTruncated);
    internal sealed record FixtureFailureRecord(int Version, FailureSite Site, long? CaptureQpc, FailureContext? Context,
        FailureCause Cause, FailureCause[] InnerCauses, bool InnerTruncated, string CaptureStatus);

    internal sealed class FixtureFailure
    {
        internal const int ByteLimit = 16384;
        private readonly Func<long> clock;
        private Func<FailureContext?> context;
        private readonly Func<Exception, FailureFrame[]> frames;
        private bool capturing;
        private bool attempted;
        internal Exception? Original { get; private set; }
        internal FixtureFailureRecord? First { get; private set; }
        internal string Persistence { get; private set; } = "not-attempted";

        internal FixtureFailure(Func<long> clock, Func<FailureContext?> context, Func<Exception, FailureFrame[]>? frames = null)
        { this.clock = clock; this.context = context; this.frames = frames ?? ManagedFrames; }

        internal void SetContext(Func<FailureContext?> cachedContext) { context = cachedContext; }

        internal void Capture(Exception exception, FailureSite site)
        {
            if (Original != null || capturing) return;
            Original = exception;
            capturing = true;
            try
            {
                long? qpc = null;
                FailureContext? cached = null;
                try { qpc = clock(); } catch (Exception) { }
                try { cached = context(); } catch (Exception) { }
                List<FailureCause> inner = new List<FailureCause>();
                Exception? next = exception.InnerException;
                for (int i = 0; i < 3 && next != null; i++, next = next.InnerException) inner.Add(Cause(next));
                First = new FixtureFailureRecord(1, site, qpc, cached, Cause(exception), inner.ToArray(), next != null, "captured");
                if (JsonSerializer.SerializeToUtf8Bytes(First).Length > ByteLimit)
                    First = First with { Cause = Compact(First.Cause), InnerCauses = inner.Select(Compact).ToArray(), CaptureStatus = "captured-size-reduced" };
                if (JsonSerializer.SerializeToUtf8Bytes(First).Length > ByteLimit)
                    First = First with { Cause = First.Cause with { ManagedFrames = Array.Empty<FailureFrame>() },
                        InnerCauses = First.InnerCauses.Select(cause => cause with { ManagedFrames = Array.Empty<FailureFrame>() }).ToArray() };
            }
            catch (Exception)
            {
                First = new FixtureFailureRecord(1, site, null, null,
                    new FailureCause(Name(exception.GetType().FullName ?? "UNKNOWN"), exception.HResult, "Diagnostic collection failed; original reference retained", false, false, Array.Empty<FailureFrame>(), true),
                    Array.Empty<FailureCause>(), true, "UNKNOWN");
            }
            finally { capturing = false; }
        }

        private static FailureCause Compact(FailureCause cause) => cause with
        { Message = cause.Message.Substring(0, Math.Min(128, cause.Message.Length)), Truncated = true, ManagedFrames = cause.ManagedFrames.Take(2).ToArray(), FramesFilteredOrTruncated = true };

        internal void Run(FailureSite site, Action action)
        {
            try { action(); }
            catch (Exception exception) { Capture(exception, site); throw; }
        }

        internal void PersistTerminal(Action<byte[]> writer)
        {
            if (attempted || Original == null || capturing) return;
            attempted = true;
            Persistence = "UNKNOWN";
            try
            {
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(First);
                if (bytes.Length <= ByteLimit) { writer(bytes); Persistence = "SAVED"; }
            }
            catch (Exception) { }
        }

        private FailureCause Cause(Exception exception)
        {
            string raw = exception.Message;
            bool truncated = raw.Length > 4096;
            string input = raw.Substring(0, Math.Min(4096, raw.Length));
            string safe = Regex.Replace(input, @"\b(?:token|password|secret|authorization|api[_-]?key)\s*[:=]\s*(?:""[^""\r\n]*""|'[^'\r\n]*'|[^\s,;]+)|[""'][^""'\r\n]*[\\/][^""'\r\n]*[""']|\b[A-Za-z][A-Za-z0-9+.-]*://[^\s""'<>]+|(?:[A-Za-z]:[\\/]|\\\\|/|(?:\.{1,2}|~)[\\/]|[A-Za-z0-9_.-]+[\\/])[^\s""'<>]+|\b[A-Za-z0-9_+/=-]{24,}\b", "[redacted]", RegexOptions.IgnoreCase);
            bool redacted = safe != input;
            truncated |= safe.Length > 1024;
            safe = safe.Substring(0, Math.Min(1024, safe.Length));
            FailureFrame[] collected = frames(exception);
            FailureFrame[] filtered = collected.Where(frame => Allowed(frame.Assembly)).Take(16)
                .Select(frame => new FailureFrame(Name(frame.Assembly), Name(frame.Type), Name(frame.Method))).ToArray();
            return new FailureCause(Name(exception.GetType().FullName ?? exception.GetType().Name), exception.HResult, safe, redacted, truncated,
                filtered, collected.Length != filtered.Length || collected.Any(frame => frame.Assembly.Length > 160 || frame.Type.Length > 160 || frame.Method.Length > 160));
        }

        private static bool Allowed(string assembly) => assembly.StartsWith("CustomCaptionProbe", StringComparison.Ordinal)
            || assembly.StartsWith("System", StringComparison.Ordinal) || assembly.StartsWith("Microsoft.Web.WebView2", StringComparison.Ordinal)
            || assembly == "PresentationFramework" || assembly == "PresentationCore" || assembly == "WindowsBase" || assembly == "mscorlib";
        private static string Name(string value) => Regex.Replace(value.Substring(0, Math.Min(160, value.Length)), @"[^A-Za-z0-9_.+<>`-]", "?");
        private static FailureFrame[] ManagedFrames(Exception exception)
        {
            List<FailureFrame> result = new List<FailureFrame>();
            foreach (StackFrame frame in new StackTrace(exception, false).GetFrames())
            {
                System.Reflection.MethodBase? method = frame.GetMethod();
                if (method != null) result.Add(new FailureFrame(method.Module.Assembly.GetName().Name ?? "UNKNOWN", method.DeclaringType?.FullName ?? "UNKNOWN", method.Name));
            }
            return result.ToArray();
        }
    }
}
