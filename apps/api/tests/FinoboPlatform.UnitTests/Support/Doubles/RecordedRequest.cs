namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>One request the handler saw.</summary>
/// <param name="Attempt">Zero-based across the whole handler, so a retry is a second entry.</param>
/// <param name="ContentLength">The body's length as sent; null for a body sent chunked or no body.</param>
/// <param name="SpanUrl">The <c>url.full</c> its trace span gets from its path template; null for a request without one.</param>
internal sealed record RecordedRequest(
    int Attempt,
    HttpMethod Method,
    Uri Uri,
    string? Authorization,
    string? Body,
    long? ContentLength,
    string? SpanUrl);
