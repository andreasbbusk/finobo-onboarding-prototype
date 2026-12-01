namespace FinoboPlatform.ContractTests.Support;

/// <summary>Repeats a read until it gives the answer a test waits for.</summary>
internal static class Polling
{
    /// <summary>Reads, then again every <paramref name="interval"/> until a read is <paramref name="satisfied"/> or <paramref name="window"/> has closed.</summary>
    /// <returns>The last read, satisfied or not.</returns>
    internal static async Task<T> UntilAsync<T>(
        Func<Task<T>> read,
        Func<T, bool> satisfied,
        TimeSpan window,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(satisfied);

        var deadline = DateTimeOffset.UtcNow + window;
        var latest = await read();

        while (!satisfied(latest) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(interval, cancellationToken);

            latest = await read();
        }

        return latest;
    }
}
