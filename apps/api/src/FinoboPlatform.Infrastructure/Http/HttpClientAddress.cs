namespace FinoboPlatform.Infrastructure.Http;

/// <summary>Normalizes addresses used as <see cref="HttpClient.BaseAddress"/> values.</summary>
internal static class HttpClientAddress
{
    /// <summary>Returns <paramref name="address"/> with a trailing slash.</summary>
    internal static Uri WithTrailingSlash(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return address.AbsoluteUri.EndsWith('/') ? address : new Uri(address.AbsoluteUri + "/");
    }
}
