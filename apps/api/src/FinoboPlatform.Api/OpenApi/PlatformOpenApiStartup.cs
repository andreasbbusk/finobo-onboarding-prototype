using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Api.OpenApi.ResponseValidation;

namespace FinoboPlatform.Api.OpenApi;

/// <summary>
/// The committed OpenAPI document and the response validation ASP.NET Core lacks. All four
/// serializer settings below are load-bearing; see <c>docs/api/reference/schema-emission.md</c>.
/// </summary>
public static class PlatformOpenApiStartup
{
    /// <summary>The one document. Also the key of its provider in DI.</summary>
    internal const string DocumentName = "v1";

    /// <summary>Registers the OpenAPI document and its transformers.</summary>
    public static void AddPlatformOpenApi(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
            options.SerializerOptions.RespectNullableAnnotations = true;
        });

        builder.Services.AddOpenApi(DocumentName, options =>
        {
            options.AddSchemaTransformer<DataAnnotationsSchemaTransformer>();
            options.AddDocumentTransformer<SharedEnumNullDocumentTransformer>();
        });

        builder.Services.AddSingleton<ResponseContractProvider>();
    }

    /// <summary>Mounts response validation outside Production, and inside the error handler.</summary>
    public static void UsePlatformResponseContract(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (app.Environment.IsProduction())
        {
            return;
        }

        app.UseMiddleware<ResponseContractMiddleware>();
    }
}
