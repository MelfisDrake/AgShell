using System;
using System.Collections.Generic;
using System.Text.Json;
using CustomCaptionProbe;

namespace NativeDiagnosticsChecks
{
    internal sealed class FakeNative : IOwnHostReader
    {
        internal int OwnershipCalls, Reads;
        internal bool Foreign, Lost, Failed;
        public bool Owns(IntPtr host, IntPtr root, int pid) => ++OwnershipCalls == 1 ? !Foreign : !Lost;
        public NativeHostGeometry Read(IntPtr host, IntPtr root, int pid)
        {
            Reads++;
            return Failed ? OwnHostGeometry.Unknown(host, root, pid, "GetClientRect", 5) :
                new NativeHostGeometry(host.ToInt64(), root.ToInt64(), pid,
                    new DiagnosticBounds(-2500, -100, -1600, 700), new DiagnosticBounds(0, 0, 900, 800),
                    new DiagnosticBounds(-2500, -100, -1600, 700), "OBSERVED", null, null);
        }
    }
    internal static class Program
    {
        private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Diagnostic assertion failed"); }
        private static int Main()
        {
            GeometryClockContext context = GeometryClockContext.Parse("100", "1000", new string('a', 64));
            bool bad = false; try { GeometryClockContext.Parse("0", "1000", new string('a', 64)); } catch (ArgumentException) { bad = true; } Require(bad);
            bad = false; try { GeometryClockContext.Parse("100", "1000", "other-origin"); } catch (ArgumentException) { bad = true; } Require(bad);
            FakeNative fake = new FakeNative();
            NativeHostGeometry Read() => OwnHostGeometry.Read(new IntPtr(2), new IntPtr(1), 10, fake);
            Require(OwnHostGeometry.Read(IntPtr.Zero, new IntPtr(1), 10, fake).Status == "UNKNOWN" && fake.OwnershipCalls == 0 && fake.Reads == 0);
            fake.Foreign = true; Require(Read().FailedField == "ownership-before" && fake.Reads == 0);
            fake = new FakeNative { Lost = true }; Require(Read().FailedField == "ownership-after" && fake.Reads == 1);
            fake = new FakeNative { Failed = true }; NativeHostGeometry failure = Read(); Require(failure.Status == "UNKNOWN" && failure.ClientLocal == null && failure.NativeError == 5);
            fake = new FakeNative();
            for (int failAt = -1; failAt < 4; failAt++)
            {
                int reads = 0;
                HostRectRead Rect(bool client)
                {
                    bool fail = reads++ == failAt;
                    return fail ? new HostRectRead(null, 5) : new HostRectRead(client ? new HostRect(0, 0, 900, 800) : new HostRect(-2500, -100, -1600, 700), null);
                }
                HostPointRead Screen(int x, int y) => reads++ == failAt ? new HostPointRead(null) : new HostPointRead(new HostPoint(x - 2500, y - 100));
                NativeHostGeometry value = OwnHostGeometry.Capture(new IntPtr(2), new IntPtr(1), 10, () => Rect(false), () => Rect(true), Screen);
                if (failAt < 0) Require(value.Status == "OBSERVED" && reads == 4 && value.WindowScreen!.Left == -2500 && value.ClientScreen!.Bottom == 700);
                else
                {
                    string[] fields = { "GetWindowRect", "GetClientRect", "ClientToScreen-first", "ClientToScreen-last" };
                    Require(value.Status == "UNKNOWN" && value.FailedField == fields[failAt] && reads == failAt + 1 && value.WindowScreen == null && value.ClientScreen == null && value.NativeError == (failAt < 2 ? 5 : null));
                }
            }
            NativeHostGeometry empty = OwnHostGeometry.Capture(new IntPtr(2), new IntPtr(1), 10,
                () => new HostRectRead(new HostRect(0, 0, 0, 0), null), () => new HostRectRead(new HostRect(0, 0, 0, 0), null),
                (x, y) => new HostPointRead(new HostPoint(x, y)));
            Require(empty.Status == "UNKNOWN" && empty.FailedField == "nonpositive-native-geometry");
            long ticks = 100, generation = 1;
            GeometryLayoutState Layout() => new GeometryLayoutState(generation, false, true, true, new DiagnosticBounds(-2500, -100, -1600, 700), 144, 144, 9);
            NativeGeometryDiagnostics diagnostics = new NativeGeometryDiagnostics(context, () => ++ticks, Layout, Read);
            int baseCalls = 0;
            GeometryCallback.Run(null, "browser-position", () => baseCalls++);
            Require(baseCalls == 1 && fake.Reads == 0);
            GeometryCallback.Run(diagnostics, "browser-position", () => { Require(diagnostics.Observations.Count == 0 && fake.Reads == 0); baseCalls++; });
            Require(baseCalls == 2 && fake.Reads == 1 && diagnostics.Observations.Count == 1);
            GeometryCallbackObservation sample = diagnostics.Observations[0];
            Require(sample.BeginQpc < sample.BaseEndQpc && sample.BaseEndQpc < sample.ReadBeginQpc && sample.ReadBeginQpc < sample.ReadEndQpc && sample.ReadEndQpc < sample.EndQpc);
            Require(!sample.AtomicSample && sample.Status == "OBSERVED" && sample.Context == context && sample.Host!.WindowScreen!.Left == -2500 && sample.After!.DpiX == 144 && sample.Inner == "UNKNOWN" && sample.ControllerBounds == "UNKNOWN" && sample.Renderer == "UNKNOWN");
            GeometryCallback.Run(diagnostics, "fixture-layout", () => generation++);
            Require(diagnostics.Observations[1].Status == "UNKNOWN" && diagnostics.Observations[1].FirstCause == "generation-incompatible");
            ticks = 50; GeometryCallback.Run(diagnostics, "browser-position", () => { });
            Require(diagnostics.Observations[2].FirstCause == "clock-incompatible");
            ticks = 200;
            bool threw = false;
            try { GeometryCallback.Run(diagnostics, "browser-position", () => { baseCalls++; throw new InvalidOperationException(); }); }
            catch (InvalidOperationException) { threw = true; }
            Require(threw && baseCalls == 3 && diagnostics.Observations[3].FirstCause == "base:InvalidOperationException");
            fake.Failed = true; GeometryCallback.Run(diagnostics, "browser-position", () => { });
            Require(diagnostics.Observations[4].FirstCause == "native:GetClientRect");
            fake.Failed = false;
            for (int i = 0; i < 200; i++) GeometryCallback.Run(diagnostics, "browser-position", () => baseCalls++);
            Require(diagnostics.Observations.Count == 128 && diagnostics.Dropped == 77 && fake.Reads == 128 && baseCalls == 203);
            string saved = ""; diagnostics.Save(s => saved = s);
            using JsonDocument json = JsonDocument.Parse(saved);
            Require(json.RootElement.GetProperty("status").GetString() == "UNKNOWN" && json.RootElement.GetProperty("frames").GetProperty("nativeClient").GetString() == "host-client-local-pixels");
            diagnostics.Save(_ => throw new InvalidOperationException());
            Require(diagnostics.FirstFailure == "write:InvalidOperationException");
            diagnostics.Save(_ => throw new ArgumentException()); Require(diagnostics.FirstFailure == "write:InvalidOperationException");
            NativeGeometryDiagnostics broken = new NativeGeometryDiagnostics(context, () => 200, () => throw new ArgumentException(), Read);
            GeometryCallback.Run(broken, "browser-position", () => baseCalls++);
            Require(baseCalls == 204 && broken.FirstFailure == "begin:ArgumentException");
            NativeGeometryDiagnostics duringRead = new NativeGeometryDiagnostics(context, () => ++ticks, Layout, () => { NativeHostGeometry value = Read(); generation++; return value; });
            GeometryCallback.Run(duringRead, "browser-position", () => { });
            Require(duringRead.Observations[0].FirstCause == "generation-incompatible" && !duringRead.Observations[0].AtomicSample);
            NativeGeometryDiagnostics oversized = new NativeGeometryDiagnostics(context, () => ++ticks, Layout, Read);
            GeometryCallback.Run(oversized, new string('x', 9000), () => { });
            Require(oversized.FirstFailure == "record-size" && oversized.Dropped == 1 && oversized.Observations.Count == 0);
            NativeGeometryDiagnostics nativeThrow = new NativeGeometryDiagnostics(context, () => ++ticks, Layout, () => throw new ArgumentException());
            GeometryCallback.Run(nativeThrow, "browser-position", () => { });
            Require(nativeThrow.FirstFailure == "end:ArgumentException");
            Console.WriteLine("PASS production-linked callbacks/native-adapter/context/generation/clocks/frames/negative coordinates/DPI/firstcause/bounds/writefailure; native runtime NOTRUN");
            return 0;
        }
    }
}
