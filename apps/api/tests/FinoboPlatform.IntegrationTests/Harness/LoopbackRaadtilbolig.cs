using System.Collections.Specialized;
using System.Net;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Infrastructure.Raadtilbolig;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Raadtilbolig on a loopback socket, answering a POST with a token and anything else with a 404.</summary>
internal sealed class LoopbackRaadtilbolig : IDisposable
{
    private const string TokenPath = "/oauth2/token";

    private readonly LoopbackServer _server = LoopbackServer.Start(Answer);

    private LoopbackRaadtilbolig()
    {
    }

    /// <summary>The root the stand-in answers on.</summary>
    internal Uri Address => _server.Address;

    /// <summary>The path and headers of every request it answered, in order.</summary>
    internal IReadOnlyCollection<(string Path, NameValueCollection Headers)> Requests => _server.Requests;

    /// <summary>The provider settings that send its calls here.</summary>
    internal IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Key(nameof(RaadtilboligOptions.BaseAddress))] = Address.AbsoluteUri,
            [Key(nameof(RaadtilboligOptions.CognitoTokenUrl))] = new Uri(Address, TokenPath).AbsoluteUri,
            [Key(nameof(RaadtilboligOptions.CognitoClientId))] = "harness-client",
            [Key(nameof(RaadtilboligOptions.CognitoClientSecret))] = "harness-secret",
        };

    /// <summary>Listens on a free loopback port until disposed.</summary>
    internal static LoopbackRaadtilbolig Start() => new();

    /// <inheritdoc/>
    public void Dispose() => _server.Dispose();

    private static void Answer(HttpListenerContext context)
    {
        if (context.Request.HttpMethod != HttpMethod.Post.Method)
        {
            context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            return;
        }

        LoopbackServer.Json(context, """{"access_token":"harness-token","expires_in":3600}""");
    }

    private static string Key(string setting) => $"{RaadtilboligOptions.SectionName}:{setting}";
}
