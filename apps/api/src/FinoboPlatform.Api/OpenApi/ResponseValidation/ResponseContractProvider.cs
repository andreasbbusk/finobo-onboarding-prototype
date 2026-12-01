using FinoboPlatform.Api.OpenApi.Document;
using Microsoft.AspNetCore.OpenApi;

namespace FinoboPlatform.Api.OpenApi.ResponseValidation;

/// <summary>Builds the <see cref="ResponseContract"/> from the running host's own document, once.</summary>
// Lazy: routing receives the endpoint data sources during StartAsync, so a document built any
// earlier has empty `paths`.
internal sealed class ResponseContractProvider(IServiceProvider services)
{
    private readonly Lazy<Task<ResponseContract>> _contract = new(() => LoadAsync(services));

    /// <summary>The compiled contract, built on first use and cached.</summary>
    internal Task<ResponseContract> GetAsync() => _contract.Value;

    private static async Task<ResponseContract> LoadAsync(IServiceProvider services)
    {
        var provider = services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
            PlatformOpenApiStartup.DocumentName);

        var document = await provider.GetOpenApiDocumentAsync(CancellationToken.None);

        return ResponseContract.FromDocument(OpenApiDocumentJson.Serialize(document));
    }
}
