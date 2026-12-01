namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>One HubSpot call, described for <see cref="HubSpotTransport"/>.</summary>
/// <param name="Operation">An identifier-free name such as <c>contacts.search</c>: it reaches logs and Sentry.</param>
/// <param name="Path">Relative to the API root, with every value in it already escaped.</param>
public sealed record HubSpotRequest(string Operation, HttpMethod Method, string Path)
{
    /// <summary>The path with each identifier in it named, such as <c>crm/v3/objects/contacts/{id}</c>, which its trace shows instead.</summary>
    public string? PathTemplate { get; init; }

    /// <summary>Serialized as the JSON body, where the call has one.</summary>
    public object? Body { get; init; }

    /// <summary>Whether a <c>POST</c> only reads, as search and batch read do, so a transient failure may be retried.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>The call's own deadline over its retry, the portal check and the body, where it needs a shorter one.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Whether a transient failure may be retried: a <c>GET</c>, or a <c>POST</c> marked read-only.</summary>
    internal bool IsReplayable => Method == HttpMethod.Get || (Method == HttpMethod.Post && IsReadOnly);
}
