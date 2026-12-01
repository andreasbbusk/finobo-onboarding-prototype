using System.Net;
using System.Text;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Raadtilbolig stood in for at the socket: a token for any Cognito call and M1's recorded rate quotes.</summary>
internal sealed class RecordedRaadtilbolig : HttpMessageHandler
{
    private const string TokenUrl = "https://auth.example.com/oauth2/token";

    /// <summary>The provider settings that make it configured, so its calls reach this stand-in.</summary>
    internal static IReadOnlyDictionary<string, string?> Settings { get; } =
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Key(nameof(RaadtilboligOptions.CognitoTokenUrl))] = TokenUrl,
            [Key(nameof(RaadtilboligOptions.CognitoClientId))] = "harness-client",
            [Key(nameof(RaadtilboligOptions.CognitoClientSecret))] = "harness-secret",
        };

    /// <summary>Puts this stand-in under the provider's two clients, so no call leaves the process.</summary>
    internal static void Swap(IServiceCollection services)
    {
        services.AddHttpClient(RaadtilboligAccessTokens.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new RecordedRaadtilbolig());
        services.AddHttpClient(RaadtilboligTransport.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new RecordedRaadtilbolig());
    }

    /// <summary>Answers a token call with a token and a rates call with M1's recorded variable set.</summary>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromResult(Json(request.RequestUri?.AbsoluteUri == TokenUrl
            ? """{"access_token":"harness-token","expires_in":3600}"""
            : RecordedRateQuotes.Response()));
    }

    private static string Key(string setting) => $"{RaadtilboligOptions.SectionName}:{setting}";

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
