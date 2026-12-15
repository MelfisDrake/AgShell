using System.Text;

namespace AgShell.Live.Tests
{
    internal static class TestProgram
    {
        public static async Task<int> Main(string[] args)
        {
            if (args.Length != 2 || args[0] != "device-attributes") return 2;
            try
            {
                _ = Console.KeyAvailable;
                Console.Write("probe-ready");
                using CancellationTokenSource ready = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                while (!File.Exists(args[1])) await Task.Delay(20, ready.Token);
                Console.Write("probe-query\u001b[c");
                StringBuilder received = new StringBuilder();
                DateTime deadline = DateTime.UtcNow.AddSeconds(4);
                while (DateTime.UtcNow < deadline)
                {
                    if (Console.KeyAvailable) received.Append(Console.ReadKey(true).KeyChar);
                    else await Task.Delay(20);
                }

                Console.WriteLine("got:" + received.ToString().Replace("\u001b", "ESC") + ":end");
                await Task.Delay(TimeSpan.FromSeconds(30));
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }
    }
}
