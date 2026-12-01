namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Reads a body that should be a small JSON object, and never past a cap.</summary>
internal static class HubSpotBoundedBody
{
    /// <summary>
    /// The most read of an error or account-info body: each is a small JSON object, and a gateway page can be large.
    /// </summary>
    internal const int MaxBytes = 64 * 1024;

    /// <summary>The body as UTF-8 bytes, so a bogus charset header cannot throw.</summary>
    /// <returns><see langword="null"/> where the body is longer than <see cref="MaxBytes"/>.</returns>
    // Called inside the handler chain too, where HttpClient's download cap does not reach.
    internal static async Task<MemoryStream?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        // One byte past the cap tells an oversized body from one exactly at it, without reading further.
        var buffer = new byte[MaxBytes + 1];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);

        return length > MaxBytes ? null : new MemoryStream(buffer, 0, length, writable: false);
    }
}
