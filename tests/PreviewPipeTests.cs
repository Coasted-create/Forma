using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Forma;

internal static class PreviewPipeTests
{
    internal static void Run(Action<string, bool> check)
    {
        if (!OperatingSystem.IsWindows()) return;
        var name = "Forma.Tests." + Guid.NewGuid().ToString("N");
        const string request = "{\"command\":\"Näschen\"}";
        const string ok = "{\"ok\":true}";
        var frameThread = Environment.CurrentManagedThreadId;
        int callbacks = 0;
        bool onFrame = true;
        string Echo(string data)
        {
            callbacks++;
            onFrame &= Environment.CurrentManagedThreadId == frameThread;
            return data;
        }
        NamedPipeClientStream Connect()
        {
            var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try { client.Connect(3000); return client; }
            catch { client.Dispose(); throw; }
        }
        string? Exchange(PreviewPipe pipe, byte[] input, Func<string, string>? handler)
        {
            using var client = Connect();
            using var guard = new CancellationTokenSource(6000);
            client.WriteAsync(input, guard.Token).AsTask().GetAwaiter().GetResult();
            using var reader = new StreamReader(client, new UTF8Encoding(false, true), false);
            var reply = reader.ReadLineAsync(guard.Token).AsTask();
            while (!reply.IsCompleted)
            {
                if (handler != null) pipe.Pump(handler);
                Thread.Sleep(1);
            }
            return reply.GetAwaiter().GetResult();
        }
        static byte[] Frame(string value) => Encoding.UTF8.GetBytes(value + "\n");
        static bool Error(string? line) => line?.StartsWith("{\"ok\":false,\"error\":\"", StringComparison.Ordinal) == true;

        using var listener = new PreviewPipe(name);
        check("preview pipe: unique local instance starts", !listener.Failed);
        if (listener.Failed) return;
        using (var conflict = new PreviewPipe(name))
            check("preview pipe: conflicting session fails closed", conflict.Failed);
        listener.Pump(Echo);
        check("preview pipe: one UTF-8 call on the frame thread", Exchange(listener, Frame(request), Echo) == request &&
            callbacks == 1 && onFrame);
        var boundary = "{\"s\":\"" + new string('x', 16_384 - 8) + "\"}";
        check("preview pipe: exact payload boundary", Exchange(listener, Frame(boundary), Echo) == boundary);
        int before = callbacks;
        check("preview pipe: reject BOM, malformed UTF-8 and extra lines before dispatch",
            Error(Exchange(listener, [0xef, 0xbb, 0xbf, ..Frame(request)], Echo)) &&
            Error(Exchange(listener, [0xc0, 0xaf, 10], Echo)) &&
            Error(Exchange(listener, Frame("{}\n{}"), Echo)) && callbacks == before);
        check("preview pipe: reject excess request bytes", Error(Exchange(listener, Frame(boundary + " "), Echo)) && callbacks == before);
        check("preview pipe: stalled partial request expires without dispatch",
            Exchange(listener, [(byte)'{'], Echo) == "{\"ok\":false,\"error\":\"read_timeout\"}" && callbacks == before);
        var catalog = "{\"s\":\"" + new string('x', 256 * 1024 - 9) + "\"}";
        check("preview pipe: exact 256 KiB response including LF", Exchange(listener, Frame(request), _ => catalog) == catalog);
        check("preview pipe: response byte limit, newline and exception details contained",
            Error(Exchange(listener, Frame(request), _ => new string('ä', 140_000))) &&
            Error(Exchange(listener, Frame(request), _ => "{}\n{}")) &&
            Exchange(listener, Frame(request), _ => throw new Exception("sensitive")) == "{\"ok\":false,\"error\":\"handler_failed\"}");
        check("preview pipe: stalled dispatch times out", Exchange(listener, Frame(request), null) ==
            "{\"ok\":false,\"error\":\"dispatch_timeout\"}");
        listener.Pump(Echo);
        check("preview pipe: expired request cannot execute on the next frame", callbacks == before);
        using (var disconnected = Connect())
        {
            disconnected.Write(Frame(request));
            Thread.Sleep(25);
        }
        check("preview pipe: disconnected request is dropped before next client",
            Exchange(listener, Frame(ok), Echo) == ok && callbacks == before + 1);
        using var pending = Connect();
        pending.Write(Frame(request));
        Thread.Sleep(25);
        var watch = Stopwatch.StartNew();
        listener.Dispose();
        listener.Dispose();
        listener.Pump(Echo);
        check("preview pipe: disabling cancels pending dispatch and joins listener", !listener.Failed &&
            callbacks == before + 1 && watch.ElapsedMilliseconds < 1800);
        using var restarted = new PreviewPipe(name);
        check("preview pipe: re-enable uses a fresh queue", !restarted.Failed &&
            Exchange(restarted, Frame(ok), Echo) == ok && callbacks == before + 2 && onFrame);
        using var partial = Connect();
        partial.Write("{"u8);
        Thread.Sleep(25);
        watch.Restart();
        restarted.Dispose();
        check("preview pipe: disabling interrupts a partial read", !restarted.Failed && watch.ElapsedMilliseconds < 1800);
    }
}
