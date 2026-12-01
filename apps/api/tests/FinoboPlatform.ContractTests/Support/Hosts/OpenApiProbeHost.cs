using System.Text.Json.Nodes;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.ContractTests.Support.Probes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// A host carrying the contract pipeline and the probe endpoints that exercise
/// it — the shapes <c>/health</c> does not have.
/// </summary>
internal sealed class OpenApiProbeHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private OpenApiProbeHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>Starts the host and its probe endpoints.</summary>
    internal static async Task<OpenApiProbeHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();
        builder.AddPlatformLogging();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();

        // A second resolver: the Api's resolves only that project's shapes, so the probe shapes need a
        // call site here. The two accumulate.
        builder.Services.AddProbeValidation();

        var app = builder.Build();
        app.UsePlatformErrorHandling();
        app.UsePlatformResponseContract();
        MapProbes(app);

        await app.StartAsync();
        return new OpenApiProbeHost(app);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>The document this host emits, as JSON.</summary>
    internal async Task<JsonObject> GetDocumentAsync()
    {
        var provider = _app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
            PlatformOpenApiStartup.DocumentName);

        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);

        return OpenApiDocumentJson.Serialize(document);
    }

    private static void MapProbes(WebApplication app)
    {
        MapSchemaProbes(app);
        MapResponseProbes(app);
    }

    /// <summary>The shapes the emitter has to be corrected on.</summary>
    private static void MapSchemaProbes(WebApplication app)
    {
        app.MapPost(OpenApiProbes.AnnotationsPath, (AnnotationProbe body) => TypedResults.Ok(body))
            .WithName(OpenApiProbes.AnnotationsOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        app.MapPost(OpenApiProbes.EnumOrderPath, (EnumOrderProbe body) => TypedResults.Ok(body))
            .WithName(OpenApiProbes.EnumOrderOperation)
            .WithTags(OpenApiProbes.ProbeTag);
    }

    /// <summary>One response per way a body can disagree with its published schema.</summary>
    private static void MapResponseProbes(WebApplication app)
    {
        app.MapGet(OpenApiProbes.MatchingResponsePath, () => TypedResults.Ok(new ProbeShape("ok")))
            .WithName(OpenApiProbes.MatchingResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        // Publishes ProbeShape and returns something else, which is the drift the
        // response-validation middleware exists to catch.
        app.MapGet(OpenApiProbes.MismatchedResponsePath, () => Results.Json(new WrongProbeShape(1)))
            .Produces<ProbeShape>()
            .WithName(OpenApiProbes.MismatchedResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        // Only the formatted property fails its schema. Hoisted into a component, where JsonSchema.Net
        // asserts a format whether or not assertion was required.
        app.MapGet(
                OpenApiProbes.BadFormatResponsePath,
                () => TypedResults.Ok(new AnnotationProbe("nope", true, false, "fast", 1m, 2)))
            .WithName(OpenApiProbes.BadFormatResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        // The other side of that pair: a Guid is not hoisted, so its format:uuid is
        // published inline, where an unrequired format stays an annotation.
        app.MapGet(OpenApiProbes.BadInlineFormatResponsePath, () => Results.Json("not-a-uuid"))
            .Produces<Guid>()
            .WithName(OpenApiProbes.BadInlineFormatResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        // Publishes ProbeShape and returns it with one field more — the drift a
        // generated client rejects as a parse failure.
        app.MapGet(OpenApiProbes.GrownResponsePath, () => Results.Json(new GrownProbeShape("ok", "field")))
            .Produces<ProbeShape>()
            .WithName(OpenApiProbes.GrownResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        // A client abort as the result sees it: the write is cancelled, so the body stays empty.
        app.MapGet(OpenApiProbes.AbortedResponsePath, (HttpContext context) =>
            {
                context.RequestAborted = new CancellationToken(canceled: true);
                return TypedResults.Ok(new ProbeShape("ok"));
            })
            .WithName(OpenApiProbes.AbortedResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);

        app.MapGet(OpenApiProbes.EmptyResponsePath, () => Results.Content(string.Empty, "application/json"))
            .Produces<ProbeShape>()
            .WithName(OpenApiProbes.EmptyResponseOperation)
            .WithTags(OpenApiProbes.ProbeTag);
    }
}
