namespace FinoboPlatform.Api.Auth.Schemes;

/// <summary>The <c>Authorization: Bearer …</c> credential a request presented, if any.</summary>
internal static class BearerToken
{
    private const string Prefix = "Bearer ";

    /// <summary>The bearer credential a request presented.</summary>
    /// <returns>The token after the scheme, or <c>null</c> where no usable bearer header is present.</returns>
    internal static string? Presented(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Case-sensitive with the trailing space, so the lower case RFC 6750 permits is refused, as is a
        // repeated header. The case rule has no recorded reason (docs/api/shared/auth-guards.md).
        var header = request.Headers.Authorization;
        if (header.Count != 1 || header[0] is not { } value || !value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var token = value[Prefix.Length..].Trim();

        return token.Length == 0 ? null : token;
    }
}
