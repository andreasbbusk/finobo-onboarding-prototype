using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.ContractTests.Support.Probes;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>
/// Architecture rule 6 for requests: the DataAnnotations the document publishes are the ones the
/// API applies, since minimal API binding runs none by itself.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RequestContractTests
{
    private static readonly AnnotationProbe Valid = new("person@finobo.dk", true, false, "fast", 1m, 2);

    [Fact]
    public async Task A_body_that_satisfies_its_annotations_is_accepted()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await PostAsync(host, Valid);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", true, "fast")]
    [InlineData("person@finobo.dk", false, "fast")]
    [InlineData("person@finobo.dk", true, "unknown-source")]
    public async Task A_body_that_breaks_an_annotation_is_rejected(string email, bool accepted, string source)
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await PostAsync(host, Valid with { Email = email, Accepted = accepted, Source = source });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_rejection_is_answered_with_the_error_envelope()
    {
        await using var host = await OpenApiProbeHost.StartAsync();

        using var response = await PostAsync(host, Valid with { Email = "not-an-email" });
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        using var payload = JsonDocument.Parse(body);
        var error = payload.RootElement.GetProperty("error");

        Assert.Equal("bad_request", error.GetProperty("code").GetString());
        Assert.Equal("Request validation failed", error.GetProperty("message").GetString());
        // details is the framework's member-name-to-messages map, keyed by CLR name rather than wire
        // name; apps/web branches on ApiError.code, never on this.
        var details = error.GetProperty("details");

        Assert.Equal(JsonValueKind.Object, details.ValueKind);
        Assert.True(details.TryGetProperty("Email", out _));
    }

    private static Task<HttpResponseMessage> PostAsync(OpenApiProbeHost host, AnnotationProbe body) =>
        host.Client.PostAsJsonAsync(
            OpenApiProbes.AnnotationsPath, body, TestContext.Current.CancellationToken);
}
