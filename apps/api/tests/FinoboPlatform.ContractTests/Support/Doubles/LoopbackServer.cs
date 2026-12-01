using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>An HTTP server on a loopback socket that answers through a test's function and keeps every request's path and headers.</summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly HttpListener _listener;

    private readonly Action<HttpListenerContext> _answer;

    private readonly ConcurrentQueue<(string Path, NameValueCollection Headers)> _requests = new();

    private LoopbackServer(HttpListener listener, Uri address, Action<HttpListenerContext> answer)
    {
        _listener = listener;
        Address = address;
        _answer = answer;
    }

    /// <summary>The root the server answers on.</summary>
    internal Uri Address { get; }

    /// <summary>The path and headers of every request it answered, in order.</summary>
    internal IReadOnlyCollection<(string Path, NameValueCollection Headers)> Requests => _requests;

    /// <summary>Listens on a free loopback port until disposed, answering through <paramref name="answer"/> or with an empty JSON object.</summary>
    internal static LoopbackServer Start(Action<HttpListenerContext>? answer = null)
    {
        // A socket, since only the client's own handler starts a call's span, and HttpListener starts no span of its own.
        var address = new Uri($"http://127.0.0.1:{FreePort()}/");
        var listener = new HttpListener();
        listener.Prefixes.Add(address.AbsoluteUri);
        listener.Start();

        var server = new LoopbackServer(listener, address, answer ?? (context => Json(context, "{}")));
        _ = server.AnswerAsync();

        return server;
    }

    /// <summary>Answers <paramref name="context"/> with <paramref name="body"/> as JSON.</summary>
    internal static void Json(HttpListenerContext context, string body)
    {
        context.Response.ContentType = "application/json";
        context.Response.OutputStream.Write(Encoding.UTF8.GetBytes(body));
    }

    /// <inheritdoc/>
    public void Dispose() => _listener.Close();

    private async Task AnswerAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception) when (!_listener.IsListening)
            {
                return;
            }

            _requests.Enqueue((context.Request.Url!.AbsolutePath, new NameValueCollection(context.Request.Headers)));
            using (context.Response)
            {
                _answer(context);
            }
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();

        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
