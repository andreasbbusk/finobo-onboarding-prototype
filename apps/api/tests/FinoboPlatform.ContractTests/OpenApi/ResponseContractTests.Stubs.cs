using System.Net;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

public sealed partial class ResponseContractTests
{
    /// <summary>
    /// One row per stub in <c>Api/Modules/Stub/</c>, on <see cref="StubApiHost"/>. The row
    /// moves to its module's list when the real endpoint replaces the stub.
    /// </summary>
    private static readonly (string OperationId, string Method, string Path, string? Body, StubCredential Credential)[] StubEndpoints =
    [];

    // A loop, not a theory: no stubs is the normal state, and xunit fails a theory with no rows.
    [Fact]
    public async Task Every_stub_response_matches_its_published_schema()
    {
        await using var host = await StubApiHost.StartAsync();

        foreach (var (operationId, method, path, requestBody, credential) in StubEndpoints)
        {
            using var request = StubApiHost.Request(new HttpMethod(method), path, requestBody, credential);
            using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{operationId} answered {(int)response.StatusCode}: {body}");
            var violations = ViolationsOf(operationId, 200, body);
            Assert.True(violations.Count == 0, $"{operationId}: {string.Join("; ", violations)}");
        }
    }
}
