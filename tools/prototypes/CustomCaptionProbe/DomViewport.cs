using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;

namespace CustomCaptionProbe
{
    internal sealed record DomPageState(long Generation, ulong NavigationId, bool Own, bool Navigating);
    internal enum OwnNavigationReason { Accepted, NotArmed, DuplicateStart, UnexpectedUri, Redirect, Cancelled, ContextChanged, UnexpectedSource, UnexpectedCompletion, FailedCompletion, Invalidated }
    internal sealed class OwnPageNavigation
    {
        private bool armed, started, invalid, completed, sourceSeen;
        private long generation;
        private ulong? id;
        private bool navigating, own;
        internal OwnNavigationReason Reason { get; private set; }
        internal ulong? NavigationId => id;
        internal DomPageState State => new DomPageState(generation, id ?? 0, own && !invalid, navigating);
        internal void Reject(OwnNavigationReason reason)
        {
            invalid = true; own = false; generation++; Reason = reason;
        }
        internal void Arm()
        {
            if (armed || started || invalid) { Reject(OwnNavigationReason.Invalidated); return; }
            armed = true;
        }
        internal bool Starting(ulong navigationId, bool expectedDocument, bool redirect, bool cancelled = false)
        {
            generation++; own = false; navigating = true;
            OwnNavigationReason? rejection = invalid ? OwnNavigationReason.Invalidated : !armed ? OwnNavigationReason.NotArmed :
                started ? OwnNavigationReason.DuplicateStart : !expectedDocument ? OwnNavigationReason.UnexpectedUri :
                redirect ? OwnNavigationReason.Redirect : cancelled ? OwnNavigationReason.Cancelled : null;
            if (rejection != null) { Reject(rejection.Value); return false; }
            started = true; id = navigationId; Reason = OwnNavigationReason.Accepted; return true;
        }
        internal void SourceChanged(bool expectedBlank, bool newDocument)
        {
            if (invalid || sourceSeen || !expectedBlank || !started || !navigating || completed || !newDocument)
                Reject(OwnNavigationReason.UnexpectedSource);
            sourceSeen = true;
        }
        internal bool Completed(ulong navigationId, bool success, bool expectedBlank)
        {
            bool matching = started && !completed && navigating && navigationId == id;
            completed = true; navigating = false;
            if (!matching) Reject(OwnNavigationReason.UnexpectedCompletion);
            else if (!success) Reject(OwnNavigationReason.FailedCompletion);
            else if (!expectedBlank) Reject(OwnNavigationReason.UnexpectedUri);
            else if (invalid) Reason = OwnNavigationReason.Invalidated;
            else { own = true; Reason = OwnNavigationReason.Accepted; }
            return State.Own;
        }
    }
    internal sealed record DomControlState(long Generation, string Status, string Ack, bool Valid);
    internal static class DomOwnControl
    {
        internal static bool Stopped(string directory) => File.Exists(Path.Combine(directory, "fatal.json")) || File.Exists(Path.Combine(directory, "driver-fatal.json"));
        internal static DomControlState Read(string directory, string binding)
        {
            try
            {
                if (Stopped(directory)) return new DomControlState(-1, "fatal", "", false);
                using FileStream file = new FileStream(Path.Combine(directory, "control.txt"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (file.Length > 1024) return new DomControlState(-1, "oversize", "", false);
                using StreamReader reader = new StreamReader(file);
                string[] parts = reader.ReadToEnd().Split('\n');
                bool valid = parts.Length == 8 && parts[0] == "caption-stop-v1" && parts[1] == binding && parts[7] == "end" && parts[4] == "maximize" && (parts[3] == "granted" || parts[3] == "complete") && parts[5].Length == 64 && long.TryParse(parts[2], out _) && double.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double grant) && double.IsFinite(grant) && grant >= 0 && grant < 120;
                if (!valid) return new DomControlState(-1, "invalid", "", false);
                foreach (char c in parts[5]) if (!Uri.IsHexDigit(c)) return new DomControlState(-1, "invalid-ack", "", false);
                return new DomControlState(long.Parse(parts[2], CultureInfo.InvariantCulture), parts[3], parts[5], true);
            }
            catch (Exception) { return new DomControlState(-1, "unavailable", "", false); }
        }
    }
    internal sealed record DomContext(GeometryClockContext Clock, long Root, int FixturePid, long ExpectedDriverControlGeneration,
        long FixtureOperationGeneration, long LayoutGeneration, string State, DomPageState Page, bool LayoutReady, bool SameCore, DomControlState Control, int TraceSequence = 0);
    internal sealed record DomObservation(long RequestBeginQpc, long RequestEndQpc, long? ResponseBeginQpc, long? ResponseEndQpc,
        DomContext? Before, DomContext? After, IReadOnlyDictionary<string, double?>? Metrics, string Status, string? FirstCause,
        bool AtomicSample = false, string Units = "CSS-px; devicePixelRatio and visualViewportScale dimensionless", string RendererPixels = "UNKNOWN");
    internal static class DomViewportParser
    {
        internal const int ByteLimit = 8192;
        internal static readonly string[] Fields = { "innerWidth", "innerHeight", "documentClientWidth", "documentClientHeight", "documentScrollWidth", "documentScrollHeight", "bodyScrollWidth", "bodyScrollHeight", "devicePixelRatio", "visualViewportWidth", "visualViewportHeight", "visualViewportOffsetLeft", "visualViewportOffsetTop", "visualViewportScale" };
        internal static IReadOnlyDictionary<string, double?> Parse(string raw)
        {
            if (raw.Length > ByteLimit || Encoding.UTF8.GetByteCount(raw) > ByteLimit) throw new FormatException("size");
            using JsonDocument json = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new FormatException("shape");
            Dictionary<string, double?> values = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (JsonProperty property in json.RootElement.EnumerateObject())
            {
                if (Array.IndexOf(Fields, property.Name) < 0 || values.ContainsKey(property.Name)) throw new FormatException("field");
                double? value = null;
                if (property.Value.ValueKind != JsonValueKind.Null)
                {
                    if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDouble(out double number) || !double.IsFinite(number)) throw new FormatException("number");
                    bool scale = property.Name == "devicePixelRatio" || property.Name == "visualViewportScale";
                    bool offset = property.Name.StartsWith("visualViewportOffset", StringComparison.Ordinal);
                    if (scale ? number < 0.01 || number > 100 : number > 10000000 || number < (offset ? -10000000 : 0)) throw new FormatException("range");
                    value = number;
                }
                values.Add(property.Name, value);
            }
            if (values.Count != Fields.Length) throw new FormatException("missing");
            return values;
        }
    }
    internal sealed class DomViewportCollector
    {
        internal const string Script = "(() => { const d=document.documentElement,b=document.body,v=window.visualViewport; return {innerWidth:window.innerWidth,innerHeight:window.innerHeight,documentClientWidth:d?d.clientWidth:null,documentClientHeight:d?d.clientHeight:null,documentScrollWidth:d?d.scrollWidth:null,documentScrollHeight:d?d.scrollHeight:null,bodyScrollWidth:b?b.scrollWidth:null,bodyScrollHeight:b?b.scrollHeight:null,devicePixelRatio:window.devicePixelRatio,visualViewportWidth:v?v.width:null,visualViewportHeight:v?v.height:null,visualViewportOffsetLeft:v?v.offsetLeft:null,visualViewportOffsetTop:v?v.offsetTop:null,visualViewportScale:v?v.scale:null}; })()";
        private readonly Func<long> clock;
        private readonly Func<DomContext> context;
        private readonly Func<bool> stopRequested;
        private bool attempted, stopped;
        internal int Requests { get; private set; }
        internal int Dropped { get; private set; }
        internal string? FirstCause { get; private set; }
        internal string Persistence { get; private set; } = "NOTRUN";
        internal DomObservation? Observation { get; private set; }
        internal DomViewportCollector(Func<long> clock, Func<DomContext> context, Func<bool>? stopRequested = null) { this.clock = clock; this.context = context; this.stopRequested = stopRequested ?? (() => false); }
        private void Unknown(string reason) { FirstCause ??= reason; if (Observation != null) Observation = Observation with { Status = "UNKNOWN", FirstCause = FirstCause }; }
        internal static string? Validate(DomContext before, DomContext after)
        {
            if (before.Clock != after.Clock || before.Root <= 0 || before.Root != after.Root || before.FixturePid <= 0 || before.FixturePid != after.FixturePid) return "identity-context";
            if (!before.SameCore || !after.SameCore || !before.Page.Own || !after.Page.Own || before.Page.Navigating || after.Page.Navigating || before.Page != after.Page) return "own-navigation";
            if (before.State != "Maximized" || before.State != after.State || !before.LayoutReady || !after.LayoutReady) return "state-layout";
            if (!before.Control.Valid || !after.Control.Valid || before.Control.Generation != 2 || before.Control.Generation != after.Control.Generation || before.Control.Ack != after.Control.Ack) return "control-generation-or-STOP";
            if (before.ExpectedDriverControlGeneration != 2 || before.ExpectedDriverControlGeneration != after.ExpectedDriverControlGeneration || before.FixtureOperationGeneration != 1 || before.FixtureOperationGeneration != after.FixtureOperationGeneration || before.LayoutGeneration != after.LayoutGeneration) return "generation";
            return null;
        }
        internal async Task Request(Func<string, Task<string>> execute, Action persist)
        {
            if (attempted || stopped) { Dropped++; return; }
            attempted = true;
            try
            {
                if (stopRequested()) { Stop(); return; }
                long begin = clock(); DomContext before = context();
                Observation = new DomObservation(begin, begin, null, null, before, null, null, "UNKNOWN", "pending");
                string? rejected = Validate(before, before);
                if (rejected != null) { Unknown(rejected); persist(); return; }
                if (begin < before.Clock.Origin || (begin - before.Clock.Origin) / (double)before.Clock.Frequency >= 120) { Unknown("deadline-clock"); persist(); return; }
                Requests++;
                Task<string> task = execute(Script);
                Observation = Observation with { RequestEndQpc = clock() };
                persist();
                string raw = await task;
                if (stopped || stopRequested()) { Stop(); Dropped++; return; }
                long responseBegin = clock();
                Observation = Observation with { ResponseBeginQpc = responseBegin };
                DomContext after = context();
                Observation = Observation with { After = after };
                IReadOnlyDictionary<string, double?> metrics = DomViewportParser.Parse(raw);
                long end = clock();
                string? cause = Validate(before, after);
                if (begin > Observation.RequestEndQpc || responseBegin < Observation.RequestEndQpc || end < responseBegin || before.Clock.Frequency <= 0) cause ??= "clock-incompatible";
                if ((end - before.Clock.Origin) / (double)before.Clock.Frequency >= 120) cause ??= "timeout-input-deadline";
                if (metrics.Values.ContainsNull()) cause ??= "null-metric";
                if (cause != null) FirstCause ??= cause;
                Observation = Observation with { ResponseBeginQpc = responseBegin, ResponseEndQpc = end, After = after, Metrics = metrics, Status = FirstCause == null ? "OBSERVED" : "UNKNOWN", FirstCause = FirstCause };
                persist();
            }
            catch (Exception e)
            {
                if (stopped || stopRequested()) { Stop(); Dropped++; return; }
                Unknown(e is FormatException || e is JsonException ? "parse:" + (e is FormatException ? e.Message : "json") : "request:" + e.GetType().Name);
                persist();
            }
        }
        internal void Stop()
        {
            stopped = true;
            if (!attempted) FirstCause ??= "NOTRUN-no-post-max-trigger";
            else if (Observation?.ResponseEndQpc == null) Unknown("STOP-incomplete");
        }
        internal void Save(Action<string> write)
        {
            try
            {
                write(JsonSerializer.Serialize(new { version = 1, status = Observation?.Status ?? "NOTRUN", FirstCause, Requests, Dropped, incomplete = attempted && Observation?.ResponseEndQpc == null, persistence = "write-attempt; successful return required", observation = Observation, cancellation = "admitted ExecuteScriptAsync is not cancellable; late completion dropped without context queries/IO", expectedControlGeneration = "plan assertion 2; driver must independently match actual admitted/completed generation; actual before/after control generation/ack captured read-only from own existing control.txt; fixture operation generation is separate" }));
                Persistence = "SAVED";
            }
            catch (Exception) { Persistence = "UNKNOWN"; Unknown("persistence"); }
        }
    }
    internal static class DomMetricExtensions
    {
        internal static bool ContainsNull(this IEnumerable<double?> values) { foreach (double? value in values) if (value == null) return true; return false; }
    }
}
