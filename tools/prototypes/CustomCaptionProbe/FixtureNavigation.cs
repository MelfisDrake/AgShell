using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace CustomCaptionProbe
{
    internal enum NavigationUriKind { Unknown, AboutBlank, Data, Other }
    internal sealed class FixtureNavigationStart
    {
        internal ulong Id { get; init; }
        internal NavigationUriKind Uri { get; init; }
        internal bool ExpectedDocument { get; init; }
        internal bool Redirected { get; init; }
        private bool cancel;
        internal Action<bool>? SetCancel { get; init; }
        internal bool Cancel { get => cancel; set { cancel = value; SetCancel?.Invoke(value); } }
    }
    internal sealed record FixtureNavigationSource(NavigationUriKind Uri, bool NewDocument);
    internal sealed record FixtureNavigationComplete(ulong Id, bool Success, NavigationUriKind Uri, int? WebErrorStatus);
    internal interface IFixtureNavigationEvents
    {
        event Action<object, FixtureNavigationStart> Starting;
        event Action<object, FixtureNavigationSource> SourceChanged;
        event Action<object, FixtureNavigationComplete> Completed;
    }
    internal sealed record NavigationCallback(int Sequence, int Kind, ulong? NavigationId, bool? IsSuccess, int? WebErrorStatus,
        bool? CancelBefore, bool? CancelAfter, NavigationUriKind Uri, bool? IsRedirected, bool? IsNewDocument,
        bool SameCore, DomPageState Before, DomPageState After, ulong? KnownNavigationId, OwnNavigationReason Reason,
        long? Qpc, GeometryClockContext? Clock);
    internal sealed class NavigationJournal
    {
        internal const int EventLimit = 32, ByteLimit = 32768;
        private readonly List<NavigationCallback> events = new List<NavigationCallback>();
        internal int Count => events.Count;
        internal bool Truncated { get; private set; }
        internal bool WriteFailed { get; private set; }
        internal void Add(NavigationCallback value, Action<string> write)
        {
            try
            {
                if (events.Count >= EventLimit) { Truncated = true; return; }
                events.Add(value);
                string json = JsonSerializer.Serialize(new { version = 1, events, Truncated, WriteFailed });
                if (Encoding.UTF8.GetByteCount(json) > ByteLimit) { events.RemoveAt(events.Count - 1); Truncated = true; return; }
                write(json);
            }
            catch (Exception) { WriteFailed = true; }
        }
    }
    internal sealed class FixtureNavigation
    {
        private readonly OwnPageNavigation page;
        private readonly object core;
        private readonly Action<NavigationCallback>? observe;
        private readonly Func<long>? clock;
        private readonly GeometryClockContext? axis;
        private readonly TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int sequence;
        private DomPageState? validated;
        internal Task<bool> Completion => completion.Task;
        internal bool Validated => validated != null && page.State == validated && page.State.Own;
        internal FixtureNavigation(OwnPageNavigation page, object core, IFixtureNavigationEvents source,
            Action<NavigationCallback>? observe = null, Func<long>? clock = null, GeometryClockContext? axis = null)
        {
            this.page = page; this.core = core; this.observe = observe; this.clock = clock; this.axis = axis;
            source.Starting += Starting; source.SourceChanged += SourceChanged; source.Completed += Completed;
        }
        internal static NavigationUriKind Classify(string? uri) => uri == null ? NavigationUriKind.Unknown :
            uri == "about:blank" ? NavigationUriKind.AboutBlank : uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? NavigationUriKind.Data : NavigationUriKind.Other;
        private void Record(int kind, object sender, DomPageState before, ulong? id, NavigationUriKind uri,
            bool? success = null, int? error = null, bool? cancelBefore = null, bool? cancelAfter = null, bool? redirect = null, bool? newDocument = null)
        {
            try
            {
                if (observe == null || sequence >= NavigationJournal.EventLimit) return;
                long? qpc = null;
                try { qpc = clock?.Invoke(); } catch (Exception) { }
                observe(new NavigationCallback(++sequence, kind, id, success, error, cancelBefore, cancelAfter, uri,
                    redirect, newDocument, ReferenceEquals(core, sender), before, page.State, page.NavigationId, page.Reason, qpc, axis));
            }
            catch (Exception) { }
        }
        internal void InvocationFailed()
        {
            page.Reject(OwnNavigationReason.Invalidated);
            completion.TrySetResult(false);
        }
        private void Starting(object sender, FixtureNavigationStart e)
        {
            DomPageState before = page.State;
            bool cancelled = e.Cancel;
            bool same = ReferenceEquals(core, sender);
            if (!same) page.Reject(OwnNavigationReason.ContextChanged);
            if (!same || !page.Starting(e.Id, e.ExpectedDocument, e.Redirected, cancelled)) e.Cancel = true;
            Record(1, sender, before, e.Id, e.Uri, cancelBefore: cancelled, cancelAfter: e.Cancel, redirect: e.Redirected);
            if (e.Cancel) completion.TrySetResult(false);
        }
        private void SourceChanged(object sender, FixtureNavigationSource e)
        {
            DomPageState before = page.State;
            if (!ReferenceEquals(core, sender)) page.Reject(OwnNavigationReason.ContextChanged);
            else page.SourceChanged(e.Uri == NavigationUriKind.AboutBlank, e.NewDocument);
            Record(2, sender, before, null, e.Uri, newDocument: e.NewDocument);
            if (page.Reason != OwnNavigationReason.Accepted) completion.TrySetResult(false);
        }
        private void Completed(object sender, FixtureNavigationComplete e)
        {
            DomPageState before = page.State;
            bool accepted;
            if (!ReferenceEquals(core, sender)) { page.Reject(OwnNavigationReason.ContextChanged); accepted = false; }
            else accepted = page.Completed(e.Id, e.Success, e.Uri == NavigationUriKind.AboutBlank);
            if (accepted) validated = page.State;
            Record(3, sender, before, e.Id, e.Uri, e.Success, e.WebErrorStatus);
            completion.TrySetResult(accepted && Validated);
        }
    }
}
