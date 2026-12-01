using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Api.Errors;

/// <summary>
/// Wires the error envelope: the terminal exception handler and the unmatched-route
/// fallback. See <c>docs/api/shared/errors.md</c>.
/// </summary>
public static class PlatformErrorHandlingStartup
{
    private const string RouteNotFoundMessage = "Route not found";

    /// <summary>Registers the exception handler and makes an unbindable body throw.</summary>
    public static void AddPlatformErrorHandling(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddSingleton<PlatformExceptionHandler>();

        // Otherwise an unbindable body short-circuits to an empty 400 without the envelope, and only
        // outside Development, so removing this looks fine locally.
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
    }

    /// <summary>Mounts the terminal exception handler. Inside the request log, outside the limiter.</summary>
    public static void UsePlatformErrorHandling(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The delegate form: AddExceptionHandler<T> falls back to IProblemDetailsService for whatever
        // its handlers decline, which would put RFC 9457 on the wire.
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = context =>
                context.RequestServices.GetRequiredService<PlatformExceptionHandler>().HandleAsync(context),

            // Drops the framework's Error line for every exception answered here, 4xx included. A category
            // filter would also drop two lines worth keeping (docs/api/shared/errors.md).
            SuppressDiagnosticsCallback = _ => true,
        });
    }

    /// <summary>Answers an unmatched route with the envelope. Register after the real endpoints.</summary>
    public static void MapPlatformNotFound(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Kept out of the description: an unmatched route is not an operation, so it belongs neither in
        // openapi.json nor under the operation-id-and-tag guard.
        app.MapFallback(context =>
                ErrorEnvelope.WriteAsync(context, 404, ApiErrorCode.NotFound, RouteNotFoundMessage))
            .ExcludeFromDescription();
    }
}
