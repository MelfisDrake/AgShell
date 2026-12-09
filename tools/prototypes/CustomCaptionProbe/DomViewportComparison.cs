using System;
using System.Collections.Generic;

namespace CustomCaptionProbe
{
    internal sealed record DomComparison(string Result, string Reason, double? RawWidthDelta, double? RawHeightDelta,
        double? ScrollbarWidthCss, double? ScrollbarHeightCss, bool AtomicSample = false, string RendererPixels = "UNKNOWN");
    internal static class DomViewportComparison
    {
        internal static DomComparison Evaluate(DomObservation? sample, GeometryClockContext clock, long root, int pid,
            long controlGeneration, long layoutGeneration, long uiaBegin, long uiaEnd, double hostWidth, double hostHeight)
        {
            DomComparison Unknown(string reason) => new DomComparison("UNKNOWN", reason, null, null, null, null);
            if (sample == null) return Unknown("missing-or-incomplete");
            DomContext? before = sample.Before, after = sample.After;
            if (sample.Status != "OBSERVED" || before == null || after == null || sample.Metrics == null || sample.ResponseEndQpc == null || sample.ResponseBeginQpc == null) return Unknown(sample.FirstCause ?? "missing-or-incomplete");
            string? invalid = DomViewportCollector.Validate(before, after);
            if (invalid != null) return Unknown(invalid);
            if (clock != before.Clock || root != before.Root || pid != before.FixturePid || controlGeneration != before.ExpectedDriverControlGeneration || layoutGeneration != before.LayoutGeneration) return Unknown("pair-context-generation");
            if (clock.Frequency <= 0 || sample.RequestBeginQpc < clock.Origin || sample.RequestEndQpc < sample.RequestBeginQpc || sample.ResponseBeginQpc < sample.RequestEndQpc || sample.ResponseEndQpc < sample.ResponseBeginQpc || uiaBegin < clock.Origin || uiaEnd < uiaBegin) return Unknown("time-axis");
            if (sample.ResponseEndQpc < uiaBegin || sample.RequestBeginQpc > uiaEnd) return Unknown("disjoint-intervals-nonatomic");
            IReadOnlyDictionary<string, double?> m = sample.Metrics;
            foreach (string field in DomViewportParser.Fields) if (!m.ContainsKey(field) || m[field] == null) return Unknown("missing-or-null-metric");
            if (!double.IsFinite(hostWidth) || !double.IsFinite(hostHeight) || hostWidth <= 0 || hostHeight <= 0) return Unknown("host-units-or-size");
            return new DomComparison("UNKNOWN", "screen-mapping-and-browser-zoom-unattested; raw-number-deltas-only; overlapping-roundtrip-is-not-atomic",
                m["innerWidth"] - hostWidth, m["innerHeight"] - hostHeight,
                m["innerWidth"] - m["documentClientWidth"], m["innerHeight"] - m["documentClientHeight"]);
        }
    }
}
