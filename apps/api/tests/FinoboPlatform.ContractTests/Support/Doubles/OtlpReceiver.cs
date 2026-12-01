using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Sentry's OTLP endpoints on a loopback socket, keeping every export request they receive.</summary>
internal sealed class OtlpReceiver : IDisposable
{
    private const string LogsPath = "/v1/logs";

    private readonly ConcurrentQueue<(string Path, byte[] Body)> _exports = new();

    private readonly LoopbackServer _server;

    private OtlpReceiver() => _server = LoopbackServer.Start(Keep);

    /// <summary>A DSN whose OTLP endpoints are this receiver.</summary>
    internal string Dsn => $"http://examplePublicKey@{_server.Address.Authority}/0";

    /// <summary>Every log record the log exports carried.</summary>
    internal IEnumerable<ExportedLog> Logs => LogExports.SelectMany(OtlpReader.Logs);

    /// <summary>The attributes of every resource the log exports carried.</summary>
    internal IEnumerable<IReadOnlyDictionary<string, object>> LogResources => LogExports.SelectMany(OtlpReader.Resources);

    /// <summary>Every span the trace exports carried.</summary>
    internal IEnumerable<ExportedSpan> Spans =>
        _exports.Where(export => !export.Path.EndsWith(LogsPath, StringComparison.Ordinal)).SelectMany(export => OtlpReader.Spans(export.Body));

    /// <summary>Every byte the log exports carried, as text, for a test that asserts something never ships.</summary>
    internal string ShippedLogs => string.Join('\n', LogExports.Select(Encoding.UTF8.GetString));

    private IEnumerable<byte[]> LogExports =>
        _exports.Where(export => export.Path.EndsWith(LogsPath, StringComparison.Ordinal)).Select(export => export.Body);

    /// <summary>Listens on a free loopback port until disposed.</summary>
    internal static OtlpReceiver Start() => new();

    /// <inheritdoc/>
    public void Dispose() => _server.Dispose();

    private void Keep(HttpListenerContext context)
    {
        using var body = new MemoryStream();
        context.Request.InputStream.CopyTo(body);
        _exports.Enqueue((context.Request.Url!.AbsolutePath, body.ToArray()));
    }
}
