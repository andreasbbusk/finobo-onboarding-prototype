using System.Net;
using System.Text;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for HubSpot at the socket: names the sandbox portal, and answers every other call with one status and body.</summary>
internal sealed class ScriptedHubSpotSocket(HttpStatusCode status, string answer = """{"category":"BAD_GATEWAY"}""") : HttpMessageHandler
{
    /// <summary>The portal the socket names, which the host must be configured with.</summary>
    internal const string PortalId = "149544227";

    private int _calls;

    /// <summary>How many calls other than the portal check reached the socket.</summary>
    internal int Calls => Volatile.Read(ref _calls);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri?.AbsolutePath.StartsWith("/account-info/", StringComparison.Ordinal) == true)
        {
            return Task.FromResult(Json(HttpStatusCode.OK, $$"""{"portalId":{{PortalId}}}"""));
        }

        Interlocked.Increment(ref _calls);

        return Task.FromResult(Json(status, answer));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
