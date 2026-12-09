using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CustomCaptionProbe
{
    internal sealed record TraceWriteFailure(string Reason, string Phase, DateTime Utc, string Type, int HResult, int? NativeCode);

    internal sealed class TracePersistence
    {
        internal const int Limit = 2048;
        private readonly string directory;
        internal int Count { get; private set; }
        internal TraceWriteFailure? FirstFailure { get; private set; }
        internal string FailureMetadata { get; private set; } = "not-needed";
        internal bool Truncated => Count >= Limit;
        internal bool CanAppend => FirstFailure == null && !Truncated;
        internal TracePersistence(string directory) { this.directory = directory; }

        internal bool Append(string record)
        {
            if (!CanAppend) return false;
            string phase = "open";
            FileStream? stream = null;
            try
            {
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(record + Environment.NewLine);
                stream = new FileStream(Path.Combine(directory, "caption-trace.jsonl"), FileMode.Append, FileAccess.Write, FileShare.Read);
                phase = "write";
                stream.Write(bytes, 0, bytes.Length);
                phase = "flush";
                stream.Flush();
                phase = "close";
                stream.Dispose();
                stream = null;
                Count++;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                FirstFailure = new TraceWriteFailure("TraceWriteFailure", phase, DateTime.UtcNow, ex.GetType().FullName!, ex.HResult,
                    (ex.HResult & unchecked((int)0xFFFF0000)) == unchecked((int)0x80070000) ? ex.HResult & 65535 : null);
                SaveFailure();
                return false;
            }
            finally
            {
                if (stream != null)
                {
                    try { stream.Dispose(); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    { Console.Error.WriteLine("TraceWriteFailure secondary-close UNKNOWN"); }
                }
            }
        }

        private void SaveFailure()
        {
            try
            {
                using FileStream target = new FileStream(Path.Combine(directory, "trace-write-failure.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(FirstFailure);
                target.Write(bytes, 0, bytes.Length);
                target.Flush();
                FailureMetadata = "written";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                FailureMetadata = "UNKNOWN";
                Console.Error.WriteLine("TraceWriteFailure metadata UNKNOWN " + JsonSerializer.Serialize(FirstFailure));
            }
        }
    }

    internal static class TraceFileIO
    {
        internal static FileStream OpenRead(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        internal static string ReadSnapshot(string path)
        {
            using FileStream stream = OpenRead(path);
            byte[] bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            return new UTF8Encoding(false, true).GetString(bytes);
        }
    }
}
