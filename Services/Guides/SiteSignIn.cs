using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Cogas.Services.Guides;

public static class SiteSignIn
{
    /// <summary>A fresh PKCE pair: the secret kept here and the SHA-256 of it shown to the site.</summary>
    public static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public static string State() => Base64Url(RandomNumberGenerator.GetBytes(24));

    public static string DeviceName() => "Cogas on " + Environment.MachineName;

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// The address on this computer the site sends the browser back to after sign-in
/// (RFC 8252): 127.0.0.1 only, a port Windows picks, one path. It answers a visit
/// that carries the expected state and turns every other one away.
/// </summary>
public sealed class LoopbackListener : IDisposable
{
    readonly TcpListener _listener;

    public LoopbackListener()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }
    public string RedirectUri => $"http://127.0.0.1:{Port}/callback";

    public async Task<string> WaitForCodeAsync(string state, TimeSpan timeout, CancellationToken ct)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var accepting = AcceptAsync(state, done, stop.Token);
        try
        {
            var first = await Task.WhenAny(done.Task, Task.Delay(timeout, ct)).ConfigureAwait(false);
            if (first == done.Task) return await done.Task.ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException("The sign-in was not finished in the browser in time.");
        }
        finally
        {
            stop.Cancel();
            try { await accepting.ConfigureAwait(false); } catch { }
        }
    }

    async Task AcceptAsync(string state, TaskCompletionSource<string> done, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
            _ = ServeAsync(client, state, done, ct); // one slow visitor must not hold up the real one
        }
    }

    static async Task ServeAsync(TcpClient client, string state, TaskCompletionSource<string> done, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                var stream = client.GetStream();
                var line = await ReadLineAsync(stream, limit.Token).ConfigureAwait(false);
                var parts = line?.Split(' ');
                if (parts is not { Length: >= 2 } || parts[0] != "GET" ||
                    !Uri.TryCreate("http://127.0.0.1" + parts[1], UriKind.Absolute, out var uri) || uri.AbsolutePath != "/callback")
                {
                    await AnswerAsync(stream, 404, "Not found", "There is nothing here.", limit.Token).ConfigureAwait(false);
                    return;
                }

                var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
                if (!SameText(query["state"], state))
                {
                    await AnswerAsync(stream, 400, "Bad request", "This is not the sign-in Cogas is waiting for.", limit.Token).ConfigureAwait(false);
                    return;
                }

                if (query["code"] is { Length: > 0 } code)
                {
                    await AnswerAsync(stream, 200, "OK", "Cogas is signed in. You can close this tab.", limit.Token).ConfigureAwait(false);
                    done.TrySetResult(code);
                }
                else
                {
                    var error = query["error"] is { Length: > 0 and <= 64 } e ? e : "no_code";
                    await AnswerAsync(stream, 200, "OK", "Cogas was not signed in. You can close this tab.", limit.Token).ConfigureAwait(false);
                    done.TrySetException(new SiteException(error, error == "access_denied"
                        ? "The sign-in was declined on the site."
                        : "The site did not complete the sign-in."));
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
            {
                // A visitor that hung up or said nothing.
            }
        }
    }

    static bool SameText(string? a, string b) =>
        a != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    /// <summary>The request line only; nothing else a browser sends is needed.</summary>
    static async Task<string?> ReadLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), ct).ConfigureAwait(false);
            if (read == 0) return null;
            length += read;
            var end = Array.IndexOf(buffer, (byte)'\n', 0, length);
            if (end >= 0) return Encoding.ASCII.GetString(buffer, 0, end).TrimEnd('\r');
        }
        return null;
    }

    static async Task AnswerAsync(NetworkStream stream, int status, string reason, string text, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(
            "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Cogas</title>" +
            "<body style=\"font:16px system-ui,sans-serif;margin:15vh auto;max-width:28em;text-align:center\">" +
            $"<p>{WebUtility.HtmlEncode(text)}</p></body></html>");
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public void Dispose() => _listener.Stop();
}
