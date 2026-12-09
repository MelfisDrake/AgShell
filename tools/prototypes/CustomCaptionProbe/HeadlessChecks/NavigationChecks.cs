using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CustomCaptionProbe;

internal static class Program
{
    private sealed class Events : IFixtureNavigationEvents
    {
        public event Action<object, FixtureNavigationStart>? Starting;
        public event Action<object, FixtureNavigationSource>? SourceChanged;
        public event Action<object, FixtureNavigationComplete>? Completed;
        internal readonly object Core = new object();
        internal readonly OwnNavigationDocument Document = new OwnNavigationDocument();
        internal string Representation => Encode(Document.Html);
        internal static string Encode(string html) => "data:text/html;charset=utf-8;base64," + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(html));
        internal bool Start(ulong id = 0, NavigationUriKind? uri = null, bool redirect = false, bool cancel = false, object? sender = null, string? raw = null)
        {
            bool actualCancel = cancel;
            FixtureNavigationStart e = new FixtureNavigationStart { Id = id, Uri = uri ?? NavigationUriKind.Data, ExpectedDocument = uri == null && Document.Matches(raw ?? Representation), Redirected = redirect, Cancel = cancel, SetCancel = value => actualCancel = value };
            Starting?.Invoke(sender ?? Core, e);
            Check(actualCancel == e.Cancel, "cancel propagated before return"); return e.Cancel;
        }
        internal void Source(bool document = true, NavigationUriKind uri = NavigationUriKind.AboutBlank, object? sender = null) => SourceChanged?.Invoke(sender ?? Core, new FixtureNavigationSource(uri, document));
        internal void Complete(ulong id = 0, bool success = true, NavigationUriKind uri = NavigationUriKind.AboutBlank, object? sender = null) => Completed?.Invoke(sender ?? Core, new FixtureNavigationComplete(id, success, uri, success ? 0 : 14));
    }
    private sealed class Case
    {
        internal readonly Events Events = new Events();
        internal readonly OwnPageNavigation Page = new OwnPageNavigation();
        internal readonly List<NavigationCallback> Records = new List<NavigationCallback>();
        internal readonly FixtureNavigation Navigation;
        internal Case(bool arm = true, Action<NavigationCallback>? sink = null, Func<long>? clock = null)
        {
            Navigation = new FixtureNavigation(Page, Events.Core, Events, sink ?? Records.Add, clock ?? (() => 123), new GeometryClockContext(100, 10, new string('a', 64)));
            if (arm) Page.Arm();
        }
    }
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); }
    private static async Task<bool> Observe(Task<bool> task, OwnPageNavigation page) => await task && page.State.Own;
    private static async Task Main()
    {
        Check(SynchronizationContext.Current == null, "managed async harness context");
        OwnPageNavigation legacyPage = new OwnPageNavigation(); legacyPage.Arm(); legacyPage.Starting(0, true, false);
        TaskCompletionSource<bool> legacy = new TaskCompletionSource<bool>();
        Task<bool> observed = Observe(legacy.Task, legacyPage);
        legacy.TrySetResult(true);
        Check(observed.IsCompleted && !await observed, "old first handler resumes before ownership handler");
        legacyPage.Completed(0, true, true);
        Check(legacyPage.State.Own, "documented own start/completion sequence was valid");
        TaskCompletionSource<bool> first = new TaskCompletionSource<bool>();
        first.TrySetResult(true);
        Check(await first.Task, "old uncorrelated completion accepted without start");

        foreach (ulong id in new[] { 0UL, 2UL, ulong.MaxValue })
        {
            Case c = new Case(); Task<bool> continuation = Observe(c.Navigation.Completion, c.Page);
            Check(!c.Events.Start(id), "own start admitted"); c.Events.Source();
            c.Events.Complete(id);
            Check(await continuation && c.Navigation.Validated, "ownership committed before async result");
            int executions = 0;
            DomContext context = new DomContext(new GeometryClockContext(100, 10, new string('a', 64)), 42, 7, 2, 1, 3, "Maximized", c.Page.State, true, true, new DomControlState(2, "granted", new string('b', 64), true));
            Dictionary<string, double> payload = new Dictionary<string, double>();
            foreach (string field in DomViewportParser.Fields) payload.Add(field, 1);
            DomViewportCollector dom = new DomViewportCollector(() => 101, () => context);
            await dom.Request(_ => { executions++; return Task.FromResult(System.Text.Json.JsonSerializer.Serialize(payload)); }, () => { });
            Check(executions == 1 && dom.Requests == 1 && dom.Observation?.Status == "OBSERVED", "legitimate own DOM admitted once");
            Check(c.Records[2].NavigationId == id && c.Records[2].KnownNavigationId == id && c.Records[2].After.Own && c.Records[2].SameCore && c.Records[2].WebErrorStatus == 0, "result/id/context diagnostics");
        }
        Dictionary<string, Action<Case>> rejected = new Dictionary<string, Action<Case>>
        {
            ["blank start"] = c => c.Events.Start(uri: NavigationUriKind.AboutBlank),
            ["data completion source"] = c => { c.Events.Start(); c.Events.Complete(uri: NavigationUriKind.Data); },
            ["unknown completion source"] = c => { c.Events.Start(); c.Events.Complete(uri: NavigationUriKind.Unknown); },
            ["unknown source"] = c => { c.Events.Start(); c.Events.Source(uri: NavigationUriKind.Unknown); },
            ["foreign"] = c => c.Events.Start(uri: NavigationUriKind.Other),
            ["data"] = c => c.Events.Start(uri: NavigationUriKind.Data),
            ["unknown"] = c => c.Events.Start(uri: NavigationUriKind.Unknown),
            ["redirect"] = c => c.Events.Start(redirect: true),
            ["prior cancellation"] = c => c.Events.Start(cancel: true),
            ["wrong starting core"] = c => c.Events.Start(sender: new object()),
            ["completion without start"] = c => c.Events.Complete(),
            ["failed completion without start"] = c => c.Events.Complete(success: false),
            ["source without start"] = c => c.Events.Source(),
            ["wrong source core"] = c => { c.Events.Start(); c.Events.Source(sender: new object()); },
            ["fragment"] = c => { c.Events.Start(); c.Events.Source(false); },
            ["foreign source"] = c => { c.Events.Start(); c.Events.Source(uri: NavigationUriKind.Other); },
            ["data source"] = c => { c.Events.Start(); c.Events.Source(uri: NavigationUriKind.Data); },
            ["duplicate source"] = c => { c.Events.Start(); c.Events.Source(); c.Events.Source(); },
            ["overlapping starts"] = c => { c.Events.Start(); c.Events.Start(1); },
            ["duplicate start"] = c => { c.Events.Start(); c.Events.Start(); },
            ["redirect after start"] = c => { c.Events.Start(); c.Events.Start(redirect: true); },
            ["wrong id"] = c => { c.Events.Start(); c.Events.Complete(1); },
            ["wrong completion core"] = c => { c.Events.Start(); c.Events.Complete(sender: new object()); },
            ["actual failure"] = c => { c.Events.Start(); c.Events.Complete(success: false); },
            ["foreign completion source"] = c => { c.Events.Start(); c.Events.Complete(uri: NavigationUriKind.Other); },
            ["rearm generation"] = c => { c.Events.Start(); c.Page.Arm(); c.Events.Complete(); }
        };
        string sample = new Events().Representation;
        Dictionary<string, Func<Events, string?>> malformed = new Dictionary<string, Func<Events, string?>>
        {
            ["null"] = _ => null,
            ["empty"] = _ => "",
            ["baseline without identity"] = _ => Events.Encode(OwnNavigationDocument.Content),
            ["different attempt/token"] = _ => sample,
            ["foreign script"] = _ => Events.Encode("<script>throw 1</script>"),
            ["blank"] = _ => "about:blank",
            ["foreign"] = _ => "https://example.invalid/",
            ["MIME"] = e => e.Representation.Replace("text/html", "text/plain"),
            ["charset"] = e => e.Representation.Replace("utf-8", "utf-16"),
            ["case"] = e => e.Representation.Replace("data:", "DATA:"),
            ["base64 case"] = e => e.Representation.Replace("base64", "BASE64"),
            ["prefix whitespace"] = e => " " + e.Representation,
            ["payload whitespace"] = e => e.Representation.Insert(40, "\n"),
            ["missing padding"] = e => e.Representation.TrimEnd('='),
            ["noncanonical pad bits"] = e => e.Representation[..^3] + "h==",
            ["extra padding"] = e => e.Representation + "=",
            ["extra byte"] = e => Events.Encode(e.Document.Html + " "),
            ["changed bytes"] = e => Events.Encode(e.Document.Html.Replace("color:white", "color:black")),
            ["wrong encoding"] = e => "data:text/html;charset=utf-8;base64," + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(e.Document.Html)),
            ["fragment"] = e => e.Representation + "#fragment",
            ["malformed base64"] = e => e.Representation[..^1] + "!",
            ["oversize"] = _ => new string('x', 100000)
        };
        foreach (KeyValuePair<string, Func<Events, string?>> entry in malformed)
        {
            Events e = new Events(); string? raw = entry.Value(e);
            Check(!e.Document.Matches(raw), entry.Key + " strict predicate rejects");
            if (raw != null) rejected.Add("representation " + entry.Key, c => c.Events.Start(raw: entry.Value(c.Events)));
        }
        foreach (KeyValuePair<string, Action<Case>> entry in rejected)
        {
            Case c = new Case(); entry.Value(c);
            foreach (NavigationCallback record in c.Records)
                if (record.Kind == 1 && record.Reason != OwnNavigationReason.Accepted)
                    Check(record.CancelAfter == true, entry.Key + " rejected start must cancel");
            c.Events.Complete();
            Check(!await c.Navigation.Completion && !c.Page.State.Own && !c.Navigation.Validated, entry.Key + " fails closed permanently");
            Check(c.Events.Start(), entry.Key + " late start remains cancelled"); c.Events.Complete();
            Check(!c.Page.State.Own, entry.Key + " invalid remains after late start/completion");
            int executed = 0;
            DomContext context = new DomContext(new GeometryClockContext(100, 10, new string('a', 64)), 42, 7, 2, 1, 3, "Maximized", c.Page.State, true, true, new DomControlState(2, "granted", new string('b', 64), true));
            DomViewportCollector dom = new DomViewportCollector(() => 101, () => context);
            await dom.Request(_ => { executed++; throw new Exception("foreign JS"); }, () => { });
            Check(executed == 0 && dom.Requests == 0, entry.Key + " DOM never admitted");
        }
        bool ownBeforeResult = false;
        Case? beforeResult = null;
        beforeResult = new Case(sink: record =>
        {
            if (record.Kind == 3) ownBeforeResult = record.After.Own && beforeResult!.Navigation.Validated && !beforeResult.Navigation.Completion.IsCompleted;
        });
        beforeResult.Events.Start(); beforeResult.Events.Complete(); Check(await beforeResult.Navigation.Completion && ownBeforeResult, "async result follows visible own snapshot");
        Case optionalSource = new Case(); optionalSource.Events.Start(2); optionalSource.Events.Complete(2);
        Check(await optionalSource.Navigation.Completion && optionalSource.Navigation.Validated, "newdoc source is optional");
        Case syncFailure = new Case(); syncFailure.Navigation.InvocationFailed();
        Check(syncFailure.Events.Start() && !await syncFailure.Navigation.Completion, "sync call failure closes admission");
        syncFailure.Events.Complete(); Check(!syncFailure.Page.State.Own, "sync failure cannot recover");
        Case rearmed = new Case(); rearmed.Page.Arm();
        Check(rearmed.Events.Start() && !await rearmed.Navigation.Completion, "rearm before start fails closed");
        Case unarmed = new Case(false); Check(unarmed.Events.Start() && !await unarmed.Navigation.Completion, "unarmed request");
        foreach (Action<Case> mutation in new Action<Case>[] { c => c.Events.Complete(), c => c.Events.Source(false), c => c.Events.Start(1), c => c.Events.Complete(1), c => c.Page.Arm() })
        {
            Case c = new Case(); c.Events.Start(); c.Events.Complete();
            Check(await c.Navigation.Completion && c.Navigation.Validated, "initial valid result");
            mutation(c); Check(!c.Navigation.Validated && !c.Page.State.Own, "post completion generation/duplicate invalidates cached admission");
        }
        Case pending = new Case(); pending.Events.Start();
        try { await pending.Navigation.Completion.WaitAsync(TimeSpan.Zero); throw new Exception("timeout accepted"); }
        catch (TimeoutException) { }
        Check(!pending.Navigation.Validated && !pending.Page.State.Own, "timeout never admits DOM");
        int lateExecutions = 0;
        DomViewportCollector stoppedDom = new DomViewportCollector(() => 101, () => throw new Exception("context after STOP"));
        stoppedDom.Stop(); pending.Events.Complete();
        await stoppedDom.Request(_ => { lateExecutions++; throw new Exception("late JS"); }, () => throw new Exception("late IO"));
        Check(lateExecutions == 0 && stoppedDom.Requests == 0 && stoppedDom.Dropped == 1, "late matching completion cannot revive stopped startup DOM");
        Check(pending.Page.State.Own && pending.Navigation.Validated, "late matching completion may own, STOP is execution barrier");
        Case stopped = new Case(); stopped.Events.Start(2);
        DomViewportCollector stoppedBeforeCompletion = new DomViewportCollector(() => 101, () => throw new Exception("STOP context"));
        stoppedBeforeCompletion.Stop(); stopped.Events.Complete(2);
        await stoppedBeforeCompletion.Request(_ => throw new Exception("STOP JS"), () => throw new Exception("STOP IO"));
        Check(stopped.Page.State.Own && stoppedBeforeCompletion.Requests == 0, "STOP alone plus late completion never executes");
        Case poison = new Case(); poison.Events.Start(); poison.Events.Start(1); poison.Events.Complete(0);
        Check(!await poison.Navigation.Completion && !poison.Navigation.Validated, "delayed completion after independent navigation");
        Case io = new Case(sink: _ => throw new Exception("IO"), clock: () => throw new Exception("clock"));
        io.Events.Start(); io.Events.Complete(); Check(await io.Navigation.Completion && io.Navigation.Validated, "diagnostic failure cannot change decision");
        Case rejectedIo = new Case(sink: _ => throw new Exception("IO"), clock: () => throw new Exception("clock"));
        rejectedIo.Events.Start(uri: NavigationUriKind.Data); rejectedIo.Events.Complete();
        Check(!await rejectedIo.Navigation.Completion && !rejectedIo.Navigation.Validated, "diagnostic failure cannot bypass rejection");
        NavigationJournal journal = new NavigationJournal(); int writes = 0, maxBytes = 0;
        Case logged = new Case(sink: r => journal.Add(r, json => { writes++; maxBytes = Math.Max(maxBytes, System.Text.Encoding.UTF8.GetByteCount(json)); Check(!json.Contains("data:text") && !json.Contains("<html") && !json.Contains("agshell-own-document"), "no raw URI/HTML"); }));
        logged.Events.Start(uri: NavigationUriKind.Data); for (int i = 0; i < 100; i++) logged.Events.Complete();
        Check(journal.Count == 32 && writes == 32 && maxBytes <= NavigationJournal.ByteLimit && !journal.WriteFailed, "bounded log count and bytes");
        NavigationJournal failed = new NavigationJournal(); Case failureRecord = new Case(); failureRecord.Events.Start(); failureRecord.Events.Complete(success: false);
        failed.Add(failureRecord.Records[1], _ => throw new Exception("IO"));
        Check(failureRecord.Records[1].IsSuccess == false && failureRecord.Records[1].WebErrorStatus == 14 && failureRecord.Records[1].Reason == OwnNavigationReason.FailedCompletion, "actual failure fields");
        Check(failed.WriteFailed, "write failure retained");
        Check(FixtureNavigation.Classify("about:blank#fragment") == NavigationUriKind.Other && FixtureNavigation.Classify("data:text/html;base64,AA==") == NavigationUriKind.Data && FixtureNavigation.Classify(null) == NavigationUriKind.Unknown, "strict classification");
        Console.WriteLine("PASS old-order and uncorrelated-result regressions; subscribed production adapter/tracker, async TCS, zero/max IDs, strict core/generation/cancel/result binding; strict own representation and rejection sequences deny DOM, duplicate/late/timeout/metadata IO, bounded numeric diagnostics; browser/native/GUI NOTRUN");
    }
}
