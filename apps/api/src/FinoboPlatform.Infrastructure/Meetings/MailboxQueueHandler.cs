using System.Collections.Concurrent;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Keeps at most <see cref="Limit"/> Graph requests to one mailbox on the wire; the others wait their turn here. See <c>docs/api/modules/meetings.md</c>.</summary>
internal sealed class MailboxQueueHandler : DelegatingHandler
{
    /// <summary>How many requests one mailbox may have on the wire at once.</summary>
    // Exchange allows about 4 concurrent requests per app and mailbox, and answers more with 429.
    internal const int Limit = 4;

    // shortcut: keyed by the path's spelling, so a mailbox named by id and by address gets two queues; the scheduler names every one by id.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _mailboxes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sends <paramref name="request"/> once its mailbox has a free slot, and frees the slot when Graph answers.</summary>
    /// <exception cref="MailboxWaitCanceledException">The wait was cancelled, so the request was never sent.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // /v1.0/users/{id-or-address}/…; a request to no mailbox, such as a group's members, is not queued.
        if (request.RequestUri?.Segments is not [_, _, "users/", var mailbox, ..])
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var queue = _mailboxes.GetOrAdd(mailbox.TrimEnd('/'), _ => new SemaphoreSlim(Limit));
        await WaitAsync(queue, cancellationToken);

        try
        {
            return await base.SendAsync(request, cancellationToken);
        }
        finally
        {
            queue.Release();
        }
    }

    private static async Task WaitAsync(SemaphoreSlim queue, CancellationToken cancellationToken)
    {
        try
        {
            await queue.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw new MailboxWaitCanceledException(cancellationToken);
        }
    }
}
