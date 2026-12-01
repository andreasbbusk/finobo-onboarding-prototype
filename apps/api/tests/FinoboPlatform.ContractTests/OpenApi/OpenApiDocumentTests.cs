using System.Text.Json.Nodes;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace FinoboPlatform.ContractTests.OpenApi;

/// <summary>The committed OpenAPI document describes the running application and names every endpoint.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OpenApiDocumentTests
{
    [Fact]
    public async Task Committed_document_describes_the_running_application()
    {
        await using var host = PlatformApiHost.Start();

        var emitted = await host.GetDocumentAsync();
        var committed = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument));

        Assert.True(
            JsonNode.DeepEquals(committed, emitted),
            $"apps/api/openapi.json is stale. Run `dotnet build` from apps/api and commit the result.\n{emitted}");

        // After a build in the same tree this passes by construction. It catches a hand-edited or stale
        // file; `git diff --exit-code` after a build catches an uncommitted change.
    }

    [Fact]
    public async Task Every_operation_carries_an_operation_id_and_a_tag()
    {
        await using var host = PlatformApiHost.Start();

        var document = await host.GetDocumentAsync();

        Assert.All(OpenApiOperations.Of(document), operation =>
        {
            Assert.False(string.IsNullOrWhiteSpace(operation.OperationId), $"{operation.Location} has no operationId");
            Assert.NotEmpty(operation.Tags);
        });
    }

    [Fact]
    public async Task Every_mapped_endpoint_is_named_and_tagged()
    {
        await using var host = PlatformApiHost.Start();

        var described = host.Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()
                is not { ExcludeFromDescription: true })
            .ToList();

        // Assert.All passes over an empty sequence, so this guard cannot go green checking nothing.
        Assert.NotEmpty(described);

        Assert.All(described, endpoint =>
        {
            Assert.NotNull(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName);
            Assert.NotEmpty(endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags ?? []);
        });
    }

    [Fact]
    public void Every_documented_operation_has_a_response_contract_case()
    {
        var documented = OperationIds().Order();
        var covered = ResponseContractTests.CoveredOperationIds.Order();

        Assert.Equal(covered, documented);
    }

    [Fact]
    public void Operation_ids_are_distinct() => Assert.Distinct(OperationIds());

    /// <summary>
    /// Every operation id the committed document publishes; an operation without one appears as its
    /// location, so a missing id fails rather than becoming a shared empty string.
    /// </summary>
    private static IReadOnlyList<string> OperationIds()
    {
        var document = JsonNode.Parse(RepositorySources.Read(RepositorySources.OpenApiDocument))!.AsObject();

        return [.. OpenApiOperations.Of(document).Select(operation => operation.OperationId ?? operation.Location)];
    }
}
