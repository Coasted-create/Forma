using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Forma;

internal static class AssistantProbe
{
    // One bounded, read-only round trip on the actual local transport. The editor must keep
    // drawing to dispatch it. Only a response from this exact permission session can pass.
    internal static async Task<bool> Check(string session, string name = "Forma.Codex.v1")
    {
        try
        {
            using var timeout = new CancellationTokenSource(4000);
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(1500, timeout.Token).ConfigureAwait(false);
            await pipe.WriteAsync("{\"op\":\"probe\"}\n"u8.ToArray(), timeout.Token).ConfigureAwait(false);
            var buffer = new byte[4096];
            int length = 0;
            while (length < buffer.Length)
            {
                int read = await pipe.ReadAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
                if (read == 0) return false;
                length += read;
                if (buffer[length - 1] != '\n') continue;
                using var json = JsonDocument.Parse(buffer.AsMemory(0, length));
                var message = json.RootElement;
                return message.GetProperty("ok").GetBoolean() && message.GetProperty("op").GetString() == "probe"
                    && message.GetProperty("session").GetString() == session;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or
            OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        return false;
    }
}
