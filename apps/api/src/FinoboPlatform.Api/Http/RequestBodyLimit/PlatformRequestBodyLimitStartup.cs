namespace FinoboPlatform.Api.Http.RequestBodyLimit;

/// <summary>Caps the request body and answers an oversized one with the error envelope.</summary>
public static class PlatformRequestBodyLimitStartup
{
    /// <summary>The largest request body the host reads, in bytes.</summary>
    internal const long MaxRequestBodyBytes = 1024 * 1024;

    /// <summary>The envelope message for a body over <see cref="MaxRequestBodyBytes"/>.</summary>
    internal const string BodyTooLargeMessage = "Request body too large";

    /// <summary>Lowers Kestrel's request-body limit to <see cref="MaxRequestBodyBytes"/>.</summary>
    public static void AddPlatformRequestBodyLimit(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Kestrel's default of 30 MB lets a few concurrent anonymous requests fill the replica's memory.
        // The largest body the contract allows is far below this limit.
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes);
    }

    /// <summary>Turns the bare 413 into the envelope. Mount it inside the error handler.</summary>
    public static void UsePlatformRequestBodyLimit(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Body binding swallows Kestrel's refusal and sets an empty 413, so it is rethrown here for
        // the exception handler to answer and log like any other framework 4xx.
        app.Use(async (context, next) =>
        {
            await next(context);

            if (context.Response.StatusCode == StatusCodes.Status413PayloadTooLarge && !context.Response.HasStarted)
            {
                throw new BadHttpRequestException(BodyTooLargeMessage, StatusCodes.Status413PayloadTooLarge);
            }
        });
    }
}
