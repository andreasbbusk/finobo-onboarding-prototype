using System.Diagnostics;

namespace FinoboPlatform.Infrastructure.Http;

/// <summary>
/// The path an outgoing call's span shows in place of its own, for a path that carries data no redaction rule
/// recognises, such as a typed address or a contact id. See <c>docs/api/shared/telemetry/sentry/traces.md</c>.
/// </summary>
internal static class UrlTemplate
{
    /// <summary>The span attribute that holds the template.</summary>
    internal const string Attribute = "url.template";

    /// <summary>The span attribute that holds the call's URL.</summary>
    internal const string FullUrlAttribute = "url.full";

    private static readonly HttpRequestOptionsKey<string> Key = new(Attribute);

    /// <summary>Marks <paramref name="request"/> with its path as <paramref name="template"/> names each value in it.</summary>
    /// <param name="template">Relative to <paramref name="baseAddress"/>, such as <c>v3/bolig/{slug}</c>.</param>
    internal static void Set(HttpRequestMessage request, Uri baseAddress, string template) =>
        Set(request, HttpClientAddress.WithTrailingSlash(baseAddress).AbsolutePath + template);

    /// <summary>Marks <paramref name="request"/> with <paramref name="template"/>, its whole path with each value in it named.</summary>
    internal static void Set(HttpRequestMessage request, string template) => request.Options.Set(Key, template);

    /// <summary>Gives <paramref name="span"/> the template its request was marked with, in its URL as well.</summary>
    internal static void Apply(Activity span, HttpRequestMessage request)
    {
        if (request.Options.TryGetValue(Key, out var template) && request.RequestUri is { IsAbsoluteUri: true } url)
        {
            span.SetTag(Attribute, template);

            // The query is dropped with the path, since a template names no query.
            span.SetTag(FullUrlAttribute, url.GetLeftPart(UriPartial.Authority) + template);
        }
    }
}
