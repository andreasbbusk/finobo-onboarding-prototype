using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Counts the recorded spans that ended, because a test client has its response before the server ends
/// the request's span.
/// </summary>
internal sealed class EndedSpans : BaseProcessor<Activity>
{
    private readonly SemaphoreSlim _ended = new(0);

    private readonly ConcurrentQueue<string?> _queries = new();

    /// <summary>Each ended span's <c>url.query</c> as the instrumentation wrote it, before the export scrub.</summary>
    internal IReadOnlyCollection<string?> Queries => _queries;

    public override void OnEnd(Activity data)
    {
        _queries.Enqueue(data.GetTagItem("url.query") as string);
        _ended.Release();
    }

    /// <summary>Waits until <paramref name="count"/> more spans have ended.</summary>
    internal async Task WaitAsync(int count)
    {
        for (var ended = 0; ended < count; ended++)
        {
            Assert.True(await _ended.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ended.Dispose();
        }

        base.Dispose(disposing);
    }
}
