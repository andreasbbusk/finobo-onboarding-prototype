using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Sentry.Extensibility;
using Sentry.Protocol.Envelopes;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Keeps the envelopes Sentry would have sent, serialized as for the wire, so an assertion also
/// covers the sections a test did not name.
/// </summary>
internal sealed class CapturingSentryTransport : ITransport
{
    private readonly ConcurrentQueue<string> _payloads = new();

    /// <summary>Every serialized envelope, in the order it was sent.</summary>
    internal IReadOnlyCollection<string> Payloads => _payloads;

    /// <summary>The serialized envelopes whose item is of <paramref name="type"/>, such as <c>event</c>.</summary>
    internal IReadOnlyList<string> Envelopes(string type) =>
        [.. _payloads.Where(payload => payload.Contains($"\"type\":\"{type}\"", StringComparison.Ordinal))];

    /// <summary>The item of the one envelope of <paramref name="type"/>, parsed.</summary>
    internal JsonElement Item(string type) => Assert.Single(Items(type));

    /// <summary>The items of the envelopes of <paramref name="type"/>, parsed, in the order they were sent.</summary>
    internal IReadOnlyList<JsonElement> Items(string type) => [.. Envelopes(type).Select(ParseItem)];

    // An envelope is its header, the item's header and the item, one line each.
    private static JsonElement ParseItem(string envelope)
    {
        using var item = JsonDocument.Parse(envelope.Split('\n')[2]);
        return item.RootElement.Clone();
    }

    public async Task SendEnvelopeAsync(Envelope envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        using var stream = new MemoryStream();
        await envelope.SerializeAsync(stream, logger: null, cancellationToken);
        _payloads.Enqueue(Encoding.UTF8.GetString(stream.ToArray()));
    }
}
