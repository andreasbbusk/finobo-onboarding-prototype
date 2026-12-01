using System.Net;
using System.Net.Http.Json;
using System.Text;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.ContractTests.Errors;

/// <summary>
/// The error envelope and the status each code arrives with, through probe endpoints: these prove
/// the middleware, not that a real endpoint reaches each code.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ErrorEnvelopeTests
{
    /// <summary>Each code's status, written out so the test states the contract rather than the implementation.</summary>
    private static readonly Dictionary<ApiErrorCode, int> ExpectedStatuses = new()
    {
        [ApiErrorCode.BadRequest] = 400,
        [ApiErrorCode.Unauthorized] = 401,
        [ApiErrorCode.Forbidden] = 403,
        [ApiErrorCode.NotFound] = 404,
        [ApiErrorCode.Conflict] = 409,
        [ApiErrorCode.TooManyRequests] = 429,
        [ApiErrorCode.InternalError] = 500,
        [ApiErrorCode.BadGateway] = 502,
        [ApiErrorCode.ValidationError] = 400,
        [ApiErrorCode.InProgress] = 409,
        [ApiErrorCode.NotConfirmed] = 504,
        [ApiErrorCode.ServiceUnavailable] = 503,
        [ApiErrorCode.DailyLimitReached] = 429,
    };

    public static TheoryData<string, int> Codes()
    {
        var data = new TheoryData<string, int>();
        foreach (var (code, status) in ExpectedStatuses)
        {
            data.Add(code.WireValue(), status);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public async Task Reaches_every_contract_code(string code, int status)
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (actualStatus, body) = await GetAsync(host, $"{PlatformTestHost.ErrorProbe}?code={code}");

        Assert.Equal(status, actualStatus);
        Assert.Contains($"\"code\":\"{code}\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Covers_every_code_the_contract_declares()
    {
        Assert.Equal(Enum.GetValues<ApiErrorCode>().Length, ExpectedStatuses.Count);
        Assert.All(Enum.GetValues<ApiErrorCode>(), code => Assert.Contains(code, ExpectedStatuses.Keys));
    }

    [Fact]
    public async Task Omits_details_where_the_path_drops_it()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, $"{PlatformTestHost.ErrorProbe}?code=unauthorized");

        Assert.Equal(401, status);
        Assert.Equal(
            """{"error":{"code":"unauthorized","message":"Authentication required"}}""",
            body);
    }

    [Fact]
    public async Task Carries_details_where_the_path_keeps_it()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, PlatformTestHost.DetailsProbe);

        Assert.Equal(400, status);
        Assert.Equal(
            """{"error":{"code":"bad_request","message":"probe failure","details":{"challengeToken":"chal_probe"}}}""",
            body);
    }

    [Fact]
    public async Task Maps_a_request_validation_failure_to_bad_request_with_issues()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, PlatformTestHost.RequestValidationProbe);

        Assert.Equal(400, status);
        Assert.Contains("\"code\":\"bad_request\"", body, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"Request validation failed\"", body, StringComparison.Ordinal);
        Assert.Contains("\"details\":[{\"code\":\"invalid_string\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Maps_a_schema_parse_failure_to_validation_error_with_issues()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, $"{PlatformTestHost.ErrorProbe}?code=validation_error");

        Assert.Equal(400, status);
        Assert.Contains("\"code\":\"validation_error\"", body, StringComparison.Ordinal);
        Assert.Contains("\"details\":[{\"code\":\"invalid_string\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Returns_an_opaque_500_for_an_unexpected_throw()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(
            host,
            $"{PlatformTestHost.ThrowingProbe}?email=kunde@example.dk");

        Assert.Equal(500, status);
        Assert.Equal(
            """{"error":{"code":"internal_error","message":"Internal server error"}}""",
            body);
    }

    [Fact]
    public async Task Honours_a_framework_4xx_instead_of_masking_it_as_a_500()
    {
        await using var host = await PlatformTestHost.StartAsync();

        // An empty body fails before the serializer runs, so it reaches the general 4xx branch.
        using var content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        using var response = await host.Client.PostAsync(
            PlatformTestHost.BodyProbe,
            content,
            TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"code\":\"bad_request\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"details\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Answers_an_unmatched_route_with_the_envelope()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, "/__does-not-exist");

        Assert.Equal(404, status);
        Assert.Equal("""{"error":{"code":"not_found","message":"Route not found"}}""", body);
    }

    [Fact]
    public async Task Answers_a_known_path_with_the_wrong_method_the_same_way()
    {
        await using var host = await PlatformTestHost.StartAsync();

        using var content = new StringContent("{}");
        using var response = await host.Client.PostAsync(
            PlatformTestHost.ClientIpProbe,
            content,
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("""{"error":{"code":"not_found","message":"Route not found"}}""", body);
    }

    [Fact]
    public async Task Keeps_a_thrown_404_distinct_from_the_unmatched_route_one()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (status, body) = await GetAsync(host, $"{PlatformTestHost.ErrorProbe}?code=not_found");

        Assert.Equal(404, status);
        Assert.Equal("""{"error":{"code":"not_found","message":"Not found"}}""", body);
    }

    [Fact]
    public async Task Escapes_a_message_the_way_json_stringify_does()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var (_, body) = await GetAsync(host, PlatformTestHost.AwkwardMessageProbe);

        // Everything but the quote survives verbatim, and the quote is escaped the
        // one way both serializers escape it.
        Assert.Contains("""prøv igen: 5 > 3 & it's late""", body, StringComparison.Ordinal);
        Assert.Contains("\\\"koden\\\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u00", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sends_the_envelope_as_json()
    {
        await using var host = await PlatformTestHost.StartAsync();

        using var response = await host.Client.GetAsync(
            $"{PlatformTestHost.ErrorProbe}?code=conflict",
            TestContext.Current.CancellationToken);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var envelope = await response.Content.ReadFromJsonAsync<JsonEnvelope>(
            TestContext.Current.CancellationToken);
        Assert.Equal("conflict", envelope?.Error.Code);
    }

    private static async Task<(int Status, string Body)> GetAsync(PlatformTestHost host, string path)
    {
        using var response = await host.Client.GetAsync(path, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        return ((int)response.StatusCode, body);
    }

    private sealed record JsonEnvelope(JsonError Error);

    private sealed record JsonError(string Code, string Message);
}
