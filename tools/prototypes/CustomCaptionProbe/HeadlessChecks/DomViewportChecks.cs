using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using CustomCaptionProbe;

internal static class Program
{
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); }
    private static string Payload(double width = 2548, double scroll = 2548, double dpr = 1, double scale = 1)
    {
        Dictionary<string, double?> m = new Dictionary<string, double?>();
        foreach (string field in DomViewportParser.Fields) m[field] = 1352;
        m["innerWidth"] = width; m["documentClientWidth"] = width - 15; m["documentScrollWidth"] = scroll;
        m["devicePixelRatio"] = dpr; m["visualViewportScale"] = scale;
        m["visualViewportOffsetLeft"] = 0; m["visualViewportOffsetTop"] = 0;
        return JsonSerializer.Serialize(m);
    }
    private static async Task Main()
    {
        GeometryClockContext axis = new GeometryClockContext(100, 10, new string('a', 64));
        DomContext context = new DomContext(axis, 42, 7, 2, 1, 3, "Maximized", new DomPageState(1, 9, true, false), true, true, new DomControlState(2, "granted", new string('b', 64), true));
        long ticks = 101;
        int executions = 0, writes = 0, reads = 0;
        DomViewportCollector New() => new DomViewportCollector(() => ticks++, () => { reads++; return context; });
        async Task<DomViewportCollector> Run(string raw)
        {
            DomViewportCollector c = New();
            await c.Request(script => { Check(script == DomViewportCollector.Script, "fixed script"); executions++; return Task.FromResult(raw); }, () => writes++);
            return c;
        }
        DomViewportCollector success = await Run(Payload());
        Check(success.Observation?.Status == "OBSERVED" && success.Requests == 1, "success");
        await success.Request(_ => throw new Exception("duplicate executed"), () => throw new Exception("duplicate persisted"));
        Check(success.Requests == 1 && success.Dropped == 1, "duplicate");
        foreach (string bad in new[] { "null", "{}", "[]", "\"text\"", "{\"innerWidth\":1e999}", Payload().Replace("2548", "null"), Payload().Replace("2548", "-1"), new string(' ', 8193), Payload().Replace("2548", "\"NaN\""), Payload().Replace("\"innerWidth\":", "\"unknown\":") })
        {
            DomViewportCollector c = await Run(bad); Check(c.Observation?.Status == "UNKNOWN" && c.FirstCause != null && c.Requests == 1, "bad schema");
        }
        DomViewportCollector thrown = New();
        await thrown.Request(_ => throw new InvalidOperationException(), () => writes++);
        Check(thrown.FirstCause == "request:InvalidOperationException", "sync throw");
        DomViewportCollector rejected = New();
        await rejected.Request(_ => Task.FromException<string>(new TimeoutException()), () => writes++);
        Check(rejected.FirstCause == "request:TimeoutException", "rejected timeout");
        TaskCompletionSource<string> pending = new TaskCompletionSource<string>();
        DomViewportCollector late = New(); Task task = late.Request(_ => pending.Task, () => writes++);
        late.Stop(); int savedWrites = writes, savedReads = reads;
        pending.SetResult(Payload()); await task;
        Check(late.FirstCause == "STOP-incomplete" && late.Dropped == 1 && writes == savedWrites && reads == savedReads, "late after STOP no IO/context");
        DomViewportCollector deadline = New(); TaskCompletionSource<string> timed = new TaskCompletionSource<string>();
        Task timedTask = deadline.Request(_ => timed.Task, () => writes++); ticks = 1300; timed.SetResult(Payload()); await timedTask;
        Check(deadline.FirstCause == "timeout-input-deadline", "no new timeout wait"); ticks = 101;
        bool externalStop = false;
        DomViewportCollector external = new DomViewportCollector(() => ticks++, () => { reads++; return context; }, () => externalStop);
        TaskCompletionSource<string> externalPending = new TaskCompletionSource<string>();
        Task externalTask = external.Request(_ => externalPending.Task, () => writes++);
        savedReads = reads; savedWrites = writes; externalStop = true; externalPending.SetResult(Payload()); await externalTask;
        Check(reads == savedReads && writes == savedWrites && external.FirstCause == "STOP-incomplete", "external STOP drops continuation");
        string serialized = JsonSerializer.Serialize(success.Observation);
        DomObservation roundtrip = JsonSerializer.Deserialize<DomObservation>(serialized)!;
        Check(roundtrip.Metrics!["innerWidth"] == 2548 && roundtrip.Before!.Control.Generation == 2, "driver typed roundtrip");
        DomContext original = context;
        foreach (DomContext changed in new[] { original with { State = "Normal" }, original with { LayoutGeneration = 4 }, original with { Page = original.Page with { Generation = 2 } }, original with { Clock = axis with { Origin = 99 } }, original with { Root = 43 }, original with { SameCore = false }, original with { FixtureOperationGeneration = 2 }, original with { Control = original.Control with { Generation = 3 } }, original with { Control = original.Control with { Valid = false } } })
        {
            context = original; DomViewportCollector c = New(); TaskCompletionSource<string> p = new TaskCompletionSource<string>();
            Task t = c.Request(_ => p.Task, () => writes++); context = changed; p.SetResult(Payload()); await t;
            Check(c.Observation?.Status == "UNKNOWN", "context change");
        }
        context = original with { Page = original.Page with { Own = false } };
        DomViewportCollector unknown = await Run(Payload()); Check(unknown.Requests == 0 && unknown.FirstCause == "own-navigation", "unknown page never executes"); context = original;
        OwnPageNavigation nav = new OwnPageNavigation(); nav.Arm(); Check(nav.Starting(9, true, false), "own start"); nav.SourceChanged(true, true); nav.Completed(9, true, true); Check(nav.State.Own, "own complete");
        nav.SourceChanged(true, false); Check(!nav.State.Own, "fragment invalid");
        Check(!nav.Starting(10, false, false), "foreign rejected");
        foreach (double width in new[] { 2548.0, 2564.0 })
        {
            DomViewportCollector c = await Run(Payload(width, 99999)); DomObservation o = c.Observation!;
            DomComparison comparison = DomViewportComparison.Evaluate(o, axis, 42, 7, 2, 3, o.RequestBeginQpc, o.ResponseEndQpc!.Value, 2548, 1352);
            Check(comparison.Result == "UNKNOWN" && comparison.RawWidthDelta == width - 2548 && comparison.ScrollbarWidthCss == 15, "raw synthetic DOM host / AX+16 / scroll not viewport");
            Check(DomViewportComparison.Evaluate(o, axis, 42, 7, 2, 3, o.ResponseEndQpc.Value + 1, o.ResponseEndQpc.Value + 2, 2548, 1352).Reason == "disjoint-intervals-nonatomic", "interval");
            Check(DomViewportComparison.Evaluate(o, axis with { Frequency = 11 }, 42, 7, 2, 3, 101, 110, 2548, 1352).Reason == "pair-context-generation", "axis");
        }
        foreach (double factor in new[] { 0.5, 1, 1.5, 2 }) { DomViewportCollector c = await Run(Payload(dpr: factor, scale: factor)); Check(c.Observation?.Status == "OBSERVED", "retain dpr scale"); }
        DomViewportCollector save = await Run(Payload()); save.Save(_ => throw new Exception()); Check(save.Persistence == "UNKNOWN" && save.FirstCause == "persistence", "write failure");
        Check(DomViewportParser.Parse(Payload())["innerWidth"] == 2548 && 2564 - 2548 == 16, "synthetic DOM=host and AX+16");
        Check(DomViewportParser.Parse(Payload(2564))["innerWidth"] == 2564 && 2564 - 2548 == 16, "synthetic DOM+16 and AX+16");
        Check(DomViewportParser.Parse(Payload(2548, 99999))["documentScrollWidth"] == 99999, "scroll extent retained separately");
        Console.WriteLine("PASS DOM production-linked fake executor/parser/navigation/comparison: bounded numeric/null/schema/oversize/nonfinite/error/timeout/late/duplicate/context/generations/intervals/units/scrollbars; no WebView/Dispatcher/Window/native/browser; one request maximum, no retries/waits/input");
    }
}
