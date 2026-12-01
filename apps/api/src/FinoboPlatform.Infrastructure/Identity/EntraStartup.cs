using Azure.Core;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Graph;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>Wires the external tenant's four clients. See <c>docs/api/shared/entra.md</c>.</summary>
public static class EntraStartup
{
    /// <summary>The permission set an app-only Graph token is minted for.</summary>
    private static readonly string[] GraphScopes = ["https://graph.microsoft.com/.default"];

    /// <summary>Registers the three native-authentication clients and the directory client for one tenant.</summary>
    /// <param name="options">A complete customer section; an incomplete one is the caller's to refuse.</param>
    public static IServiceCollection AddPlatformEntra(this IServiceCollection services, EntraOptions options) =>
        services.AddPlatformEntra(options, () => EntraGraphCredential.For(options), graphFinalHandler: null);

    /// <summary>The same, with the directory's Graph credential and final handler a test supplies.</summary>
    /// <param name="graphFinalHandler">Null for the platform's own.</param>
    internal static IServiceCollection AddPlatformEntra(
        this IServiceCollection services,
        EntraOptions options,
        Func<TokenCredential> graphCredential,
        HttpMessageHandler? graphFinalHandler)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);

        // One typed client, so the three native-authentication clients share one configuration.
        // No retry: a retried challenge re-mails the code, and a continuation token is one-shot.
        services.AddHttpClient<NativeAuthenticationTransport>(http => Configure(http, options));

        services.AddTransient<IIdentityProvider>(container => new EntraNativeAuthenticationClient(
            container.GetRequiredService<NativeAuthenticationTransport>(),
            options,
            container.GetRequiredService<TimeProvider>()));

        services.AddTransient<IIdentityRegistration>(container => new EntraNativeRegistrationClient(
            container.GetRequiredService<NativeAuthenticationTransport>(),
            options,
            container.GetRequiredService<TimeProvider>()));

        services.AddTransient<IIdentityPasswordReset>(container => new EntraNativePasswordResetClient(
            container.GetRequiredService<NativeAuthenticationTransport>(),
            options,
            container.GetRequiredService<TimeProvider>()));

        // A singleton, so the certificate is imported once and Graph's token cache survives.
        services.AddSingleton<IIdentityAdministration>(container => new EntraDirectoryClient(
            new GraphServiceClient(GraphHttp(graphFinalHandler), graphCredential(), GraphScopes),
            options.LocalIdentityIssuer,
            container.GetRequiredService<TimeProvider>()));

        return services;
    }

    // A call's path carries the customer's account id, which only the template keeps out of its span.
    private static HttpClient GraphHttp(HttpMessageHandler? finalHandler) =>
        GraphPipeline.With(new AccountPathTemplateHandler(), finalHandler);

    private static void Configure(HttpClient http, EntraOptions options)
    {
        http.BaseAddress = options.NativeAuthenticationAddress;

        // HttpClient's deadline, not a handler's, because only it spans buffering the body.
        http.Timeout = options.NativeAuthenticationTimeout;
    }
}
