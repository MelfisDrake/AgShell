using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace CustomCaptionProbe
{
    internal sealed record GeometryClockContext(long Origin, long Frequency, string Binding)
    {
        internal static GeometryClockContext Parse(string origin, string frequency, string binding)
        {
            long o = long.Parse(origin, CultureInfo.InvariantCulture);
            long f = long.Parse(frequency, CultureInfo.InvariantCulture);
            if (o <= 0 || f <= 0 || binding.Length != 64) throw new ArgumentException("Invalid diagnostic context");
            foreach (char c in binding) if (!Uri.IsHexDigit(c)) throw new ArgumentException("Invalid binding");
            return new GeometryClockContext(o, f, binding);
        }
    }

    internal sealed record DiagnosticBounds(double Left, double Top, double Right, double Bottom);
    internal sealed record GeometryLayoutState(long Generation, bool Queued, bool MeasureValid, bool ArrangeValid,
        DiagnosticBounds? WpfViewportScreen, double? DpiX, double? DpiY, int TraceSequence, bool RootMeasureValid = true, bool RootArrangeValid = true);
    internal sealed record NativeHostGeometry(long Handle, long Root, int Pid, DiagnosticBounds? WindowScreen,
        DiagnosticBounds? ClientLocal, DiagnosticBounds? ClientScreen, string Status, string? FailedField, int? NativeError);
    internal sealed record GeometryCallbackStamp(string Callback, long BeginQpc, GeometryLayoutState? Before);
    internal sealed record GeometryCallbackObservation(int Sequence, string Callback, GeometryClockContext Context,
        long BeginQpc, long BaseEndQpc, long ReadBeginQpc, long ReadEndQpc, long EndQpc,
        GeometryLayoutState? Before, GeometryLayoutState? After, NativeHostGeometry? Host, string Status, string? FirstCause,
        bool AtomicSample = false, string Inner = "UNKNOWN", string ControllerBounds = "UNKNOWN", string Renderer = "UNKNOWN");

    internal sealed class NativeGeometryDiagnostics
    {
        internal const int RecordLimit = 128;
        internal const int RecordByteLimit = 8192;
        private readonly GeometryClockContext context;
        private readonly Func<long> clock;
        private readonly Func<GeometryLayoutState> layout;
        private readonly Func<NativeHostGeometry> native;
        private int started;
        private readonly List<GeometryCallbackObservation> observations = new List<GeometryCallbackObservation>();
        internal int Dropped { get; private set; }
        internal string? FirstFailure { get; private set; }
        internal IReadOnlyList<GeometryCallbackObservation> Observations => observations.AsReadOnly();
        internal NativeGeometryDiagnostics(GeometryClockContext context, Func<long> clock,
            Func<GeometryLayoutState> layout, Func<NativeHostGeometry> native)
        { this.context = context; this.clock = clock; this.layout = layout; this.native = native; }

        internal GeometryCallbackStamp? Begin(string callback)
        {
            if (started >= RecordLimit || FirstFailure != null) { Dropped++; return null; }
            started++;
            try { return new GeometryCallbackStamp(callback, clock(), layout()); }
            catch (Exception e) { FirstFailure ??= "begin:" + e.GetType().Name; return null; }
        }

        internal void End(GeometryCallbackStamp? stamp, string? callbackFailure = null)
        {
            if (stamp == null) return;
            try
            {
                long baseEnd = clock(), readBegin = clock();
                NativeHostGeometry host = native();
                long readEnd = clock();
                GeometryLayoutState after = layout();
                long end = clock();
                string? cause = callbackFailure;
                if (cause == null && (stamp.BeginQpc < context.Origin || baseEnd < stamp.BeginQpc || readBegin < baseEnd || readEnd < readBegin || end < readEnd)) cause = "clock-incompatible";
                if (cause == null && (stamp.Before == null || stamp.Before.Generation != after.Generation)) cause = "generation-incompatible";
                if (cause == null && host.Status != "OBSERVED") cause = "native:" + host.FailedField;
                if (cause == null && (after.Queued || !after.MeasureValid || !after.ArrangeValid || !after.RootMeasureValid || !after.RootArrangeValid)) cause = "layout-pending";
                if (cause == null && (after.WpfViewportScreen == null || after.DpiX == null || after.DpiY == null)) cause = "wpf-frame-unavailable";
                GeometryCallbackObservation record = new GeometryCallbackObservation(observations.Count + 1, stamp.Callback,
                    context, stamp.BeginQpc, baseEnd, readBegin, readEnd, end, stamp.Before, after, host,
                    cause == null ? "OBSERVED" : "UNKNOWN", cause);
                if (JsonSerializer.SerializeToUtf8Bytes(record).Length > RecordByteLimit) { FirstFailure ??= "record-size"; Dropped++; return; }
                if (observations.Count >= RecordLimit) { Dropped++; return; }
                observations.Add(record);
            }
            catch (Exception e) { FirstFailure ??= "end:" + e.GetType().Name; }
        }

        internal void Save(Action<string> write)
        {
            try
            {
                bool partial = observations.Count == 0 || observations.Exists(record => record.Status == "UNKNOWN");
                write(JsonSerializer.Serialize(new { version = 1, context, status = FirstFailure == null && Dropped == 0 && !partial ? "OBSERVED" : "UNKNOWN",
                    FirstFailure, Dropped, recordLimit = RecordLimit, recordByteLimit = RecordByteLimit,
                    frames = new { wpf = "screen-physical-pixels", nativeWindow = "screen-Win32-caller-DPI-context", nativeClient = "host-client-local-pixels", nativeClientScreen = "screen-device-coordinates", dpi = "WPF TransformToDevice * 96" },
                    authority = "diagnostic-only; no input grant or completion oracle", hardRealtime = false, observations }));
            }
            catch (Exception e) { FirstFailure ??= "write:" + e.GetType().Name; }
        }
    }

    internal static class GeometryCallback
    {
        internal static void Run(NativeGeometryDiagnostics? diagnostics, string callback, Action original)
        {
            GeometryCallbackStamp? stamp = diagnostics?.Begin(callback);
            string? error = null;
            try { original(); }
            catch (Exception e) { error = "base:" + e.GetType().Name; throw; }
            finally { diagnostics?.End(stamp, error); }
        }
    }
}
