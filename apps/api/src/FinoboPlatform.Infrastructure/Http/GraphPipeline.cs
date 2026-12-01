using Microsoft.Graph;

namespace FinoboPlatform.Infrastructure.Http;

/// <summary>Builds the HTTP client a Graph client sends through.</summary>
internal static class GraphPipeline
{
    /// <summary>Graph's own middleware with <paramref name="innermost"/> added last, over <paramref name="finalHandler"/> or the platform's own.</summary>
    internal static HttpClient With(DelegatingHandler innermost, HttpMessageHandler? finalHandler = null)
    {
        // The version GraphServiceClient gives its own client, so the SdkVersion header still names the library.
        var options = new GraphClientOptions { GraphServiceLibraryClientVersion = typeof(GraphServiceClient).Assembly.GetName().Version!.ToString(3) };

        // Last, so inside the retry handler: every attempt passes through it.
        List<DelegatingHandler> handlers = [.. GraphClientFactory.CreateDefaultHandlers(options), innermost];

        return GraphClientFactory.Create(handlers, finalHandler: finalHandler);
    }
}
