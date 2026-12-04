using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CustomCaptionProbe;

namespace CaptionTraceHeadlessChecks
{
    internal static class Program
    {
        private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Headless assertion failed"); }
        private static string Folder(string root, string name) { string path = Path.Combine(root, name); Directory.CreateDirectory(path); return path; }
        private static int Main()
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Windows sharing checks required");
            string root = Folder(Path.GetTempPath(), "CaptionTraceIO-" + Guid.NewGuid().ToString("N"));
            string before = Path.Combine(root, "before.jsonl");
            File.AppendAllText(before, "{\"sequence\":1}\r\n");
            object Error(Exception ex, string phase) => new { phase, type = ex.GetType().FullName, ex.HResult, nativeCode = ex.HResult & 65535, utc = DateTime.UtcNow };
            object? beforeWrite = null, beforeRead = null;
            using (StreamReader held = new StreamReader(before))
            {
                try { File.AppendAllText(before, "{\"sequence\":2}\r\n"); }
                catch (IOException ex) { Require((ex.HResult & 65535) == 32); beforeWrite = Error(ex, "append-open"); }
            }
            using (FileStream held = new FileStream(before, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                try { File.ReadAllText(before); }
                catch (IOException ex) { Require((ex.HResult & 65535) == 32); beforeRead = Error(ex, "reader-open"); }
            }
            Require(beforeWrite != null && beforeRead != null);
            string concurrent = Folder(root, "concurrent"), path = Path.Combine(concurrent, "caption-trace.jsonl");
            File.WriteAllText(path, "");
            TracePersistence writer = new TracePersistence(concurrent);
            int done = 0, reads = 0;
            string[] input = Enumerable.Range(1, 1500).Select(i => JsonSerializer.Serialize(new { sequence = i, payload = "caption-Ж-" + new string('x', i % 127) })).ToArray();
            string expected = string.Concat(input.Select(record => record + Environment.NewLine));
            using CountdownEvent started = new CountdownEvent(4);
            Task[] readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                started.Signal();
                do { Require(expected.StartsWith(TraceFileIO.ReadSnapshot(path), StringComparison.Ordinal)); Interlocked.Increment(ref reads); } while (Volatile.Read(ref done) == 0);
            })).ToArray();
            started.Wait();
            for (int i = 1; i <= 1500; i++)
            {
                Require(writer.Append(input[i - 1]));
                if (i % 10 == 0) Thread.Sleep(1);
            }
            Volatile.Write(ref done, 1); Task.WaitAll(readers);
            string final = TraceFileIO.ReadSnapshot(path);
            Require(final == expected && writer.Count == 1500 && writer.FirstFailure == null && reads > 4);
            string[] lines = final.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++) { using JsonDocument json = JsonDocument.Parse(lines[i]); Require(json.RootElement.GetProperty("sequence").GetInt32() == i + 1); }
            using (FileStream heldReader = TraceFileIO.OpenRead(path)) Require(writer.Append("{\"sequence\":1501}"));
            using (FileStream heldWriter = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read)) Require(TraceFileIO.ReadSnapshot(path).Length > 0);
            string denied = Folder(root, "denied"); TracePersistence failure = new TracePersistence(denied);
            string failurePath = Path.Combine(denied, "caption-trace.jsonl"); File.WriteAllText(failurePath, "");
            using (FileStream held = new FileStream(failurePath, FileMode.Open, FileAccess.Read, FileShare.Read)) Require(!failure.Append("{}"));
            Require(failure.FirstFailure?.Phase == "open" && failure.FirstFailure.NativeCode == 32 && failure.Count == 0 && !failure.Truncated);
            string metadata = File.ReadAllText(Path.Combine(denied, "trace-write-failure.json"));
            Require(!failure.Append("{}") && metadata == File.ReadAllText(Path.Combine(denied, "trace-write-failure.json")));
            string access = Folder(root, "access"); Directory.CreateDirectory(Path.Combine(access, "caption-trace.jsonl"));
            TracePersistence unauthorized = new TracePersistence(access); Require(!unauthorized.Append("{}"));
            Require(unauthorized.FirstFailure?.Type == "System.UnauthorizedAccessException" && unauthorized.FirstFailure.NativeCode == 5);
            string fallback = Folder(root, "fallback"); Directory.CreateDirectory(Path.Combine(fallback, "caption-trace.jsonl")); Directory.CreateDirectory(Path.Combine(fallback, "trace-write-failure.json"));
            TracePersistence unknown = new TracePersistence(fallback); Require(!unknown.Append("{}") && unknown.FailureMetadata == "UNKNOWN");
            string limit = Folder(root, "limit"); TracePersistence bounded = new TracePersistence(limit);
            for (int i = 0; i < TracePersistence.Limit; i++) Require(bounded.Append("{}"));
            Require(!bounded.Append("{}") && bounded.Truncated && bounded.Count == 2048 && bounded.FirstFailure == null);
            string partial = Path.Combine(root, "partial.jsonl");
            using (FileStream held = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                held.Write(Encoding.UTF8.GetBytes("{\"sequence\":1")); held.Flush();
                Require(TraceFileIO.ReadSnapshot(partial) == "{\"sequence\":1");
                bool deleteDenied = false; try { File.Delete(partial); } catch (IOException ex) { deleteDenied = (ex.HResult & 65535) == 32; } Require(deleteDenied);
                bool rotationDenied = false; try { File.Move(partial, partial + ".rotated"); } catch (IOException ex) { rotationDenied = (ex.HResult & 65535) == 32; } Require(rotationDenied);
                held.Write(Encoding.UTF8.GetBytes("}\r\n")); held.Flush();
            }
            Require(TraceFileIO.ReadSnapshot(partial) == "{\"sequence\":1}\r\n");
            Console.WriteLine(JsonSerializer.Serialize(new { result = "PASS", framework = Environment.Version.ToString(), beforeWrite, beforeRead, readerTasks = 4, reads, records = 1500, bytesPreserved = true, firstFailure = failure.FirstFailure, unauthorized = unauthorized.FirstFailure, fallback = unknown.FailureMetadata, limitSeparated = true, partialTail = true, deletionRotationDeniedWhileOpen = true, shortWrite = "NOT-INJECTED: FileStream.Write void/full-buffer-or-exception; disk-full/OS fault not induced", fixture = "NOTRUN", temporaryFolder = root }));
            return 0;
        }
    }
}
